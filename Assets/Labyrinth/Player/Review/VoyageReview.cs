#if LABYRINTH_VALIDATION && !UNITY_EDITOR && !UNITY_WEBGL
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Player.Review
{
    // The launcher creates a fresh directory for each player. A regular play
    // session uses only the graceful close request. The room never sees a plan.
    internal sealed class VoyageReview : MonoBehaviour
    {
        [Serializable]
        sealed class Request
        {
            public int version = 0, seat = -1, crew = 0;
            public string seed = "", actionsSha256 = "";
            public long startUs = 0, lengthUs = 0;
            public bool movie = false, stereo = false;
        }

        [Serializable]
        sealed class Observation
        {
            public string requestSha256, buildGuid, identity, unity;
            public string os, model, cpu, gpu, api, driver, preset;
            public int seat, crew, width, height, displayWidth, displayHeight, targetRate, vSync;
            public int frames, inputs, contacts, pictures, sampleRate;
            public long sampleFrames, audioStartUs;
            public ulong cpuTimerHz;
            public bool batchMode;
        }

        string directory, beginPath, stopPath;
        double pollAfter;
        Request request;
        Observation observation;
        ReviewInput input;
        VoyageTrace trace;
        StereoCapture stereo;
        MovieCapture movie;
        Camera pendingCamera;
        long epoch, bankedUs = -1, nextPictureUs;
        int pendingFrame = -1, lastFrame = -1;
        ulong seed;
        bool begin, finishing, published, closing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install()
        {
            if (Array.IndexOf(Environment.GetCommandLineArgs(), "--review-output") < 0) return;
            var node = new GameObject("Voyage review");
            DontDestroyOnLoad(node);
            node.AddComponent<VoyageReview>();
        }

        void Start()
        {
            try
            {
                directory = DesktopPlayer.ReviewOutput;
                if (string.IsNullOrEmpty(directory)) { enabled = false; return; }
                stopPath = Path.Combine(directory, "stop");
                beginPath = Path.Combine(directory, "begin");
                string plan = Path.Combine(directory, "review.json");
                if (!File.Exists(plan)) return;
                byte[] raw = File.ReadAllBytes(plan);
                request = JsonUtility.FromJson<Request>(Encoding.UTF8.GetString(raw));
                seed = Rules.ParseSeed(request.seed);
                if (request.version != 1 || request.startUs < 0 || request.lengthUs < 0 ||
                    request.startUs > 3600000000L - request.lengthUs ||
                    (request.stereo && !request.movie) || DesktopPlayer.BeforeAdvance != null)
                    throw new InvalidDataException("Invalid review request.");
                input = new ReviewInput(Path.Combine(directory, "actions.csv"), request.actionsSha256,
                                        request.seed, request.crew, request.seat, !Application.isBatchMode);
                observation = new Observation
                {
                    requestSha256 = ReviewInput.Digest(raw), buildGuid = Application.buildGUID,
                    identity = Resources.Load<TextAsset>("Labyrinth/Build").text, unity = Application.unityVersion,
                    os = SystemInfo.operatingSystem, model = SystemInfo.deviceModel, cpu = SystemInfo.processorType,
                    gpu = SystemInfo.graphicsDeviceName, api = SystemInfo.graphicsDeviceType.ToString(),
                    driver = SystemInfo.graphicsDeviceVersion, batchMode = Application.isBatchMode,
                    cpuTimerHz = FrameTimingManager.IsFeatureEnabled() ? FrameTimingManager.GetCpuTimerFrequency() : 0,
                    preset = QualitySettings.names[QualitySettings.GetQualityLevel()],
                    targetRate = Application.targetFrameRate, vSync = QualitySettings.vSyncCount,
                    displayWidth = Application.isBatchMode ? 0 : Screen.currentResolution.width,
                    displayHeight = Application.isBatchMode ? 0 : Screen.currentResolution.height
                };
                trace = new VoyageTrace(directory);
                DesktopPlayer.BeforeAdvance = BeforeAdvance;
                DesktopPlayer.RenderedSeat += Rendered;
                if (request.movie) StartCoroutine(EndOfFrame());
            }
            catch (Exception error) { Fail(error); }
        }

        void Update()
        {
            if (closing) return;
            try
            {
                if (Time.realtimeSinceStartupAsDouble >= pollAfter)
                {
                    pollAfter = Time.realtimeSinceStartupAsDouble + 0.1;
                    if (File.Exists(stopPath))
                    {
                        closing = true;
                        // Use the normal exit path so a failed final checkpoint
                        // reaches the launcher as a nonzero process exit.
                        var player = FindAnyObjectByType<DesktopPlayer>();
                        if (player && File.Exists(Path.Combine(directory, "player-ready.json"))) player.Exit();
                        else Application.Quit();
                        return;
                    }
                    if (!begin && request != null) begin = File.Exists(beginPath);
                }
                if (published) return;
                if (finishing) Finish();
                else if (stereo) stereo.Drain();
            }
            catch (Exception error) { Fail(error); }
        }

        Command BeforeAdvance(PlaySnapshot snapshot, Command live)
        {
            var self = snapshot.Crew[snapshot.Seat];
            if (epoch != 0 && !finishing && !closing)
            {
                try
                {
                    var command = input.Next(self, live);
                    trace.Input(snapshot, command);
                    return command;
                }
                catch (Exception error) { Fail(error); }
            }
            return new Command(live.Sequence, default, self.Yaw, self.Pitch, Verb.None, self.Selected);
        }

        long Elapsed(long stamp) => (long)((stamp - epoch) * (1000000.0 / Stopwatch.Frequency));

        void Rendered(ViewFrame view, IReadOnlyList<PlayContact> sounds, Camera camera)
        {
            if (!begin || closing || finishing || Time.frameCount == lastFrame) return;
            long now = Stopwatch.GetTimestamp();
            try
            {
                var state = view.Current;
                int crew = 0;
                for (int i = 0; i < state.Crew.Count; ++i)
                    if (state.Crew[i].Online) ++crew;
                if (epoch == 0 && crew < request.crew) return;
                if (crew != request.crew || state.Seat != request.seat || state.Island.Seed != seed ||
                    !state.Crew[state.Seat].Online || state.Won != (state.Grip == Grip.Secured))
                    throw new InvalidDataException("Crew or voyage changed during review.");
                if (epoch == 0)
                {
                    epoch = now;
                    observation.seat = state.Seat;
                    observation.crew = crew;
                    observation.width = camera.pixelWidth;
                    observation.height = camera.pixelHeight;
                }
                if ((Application.isBatchMode && !camera.targetTexture) ||
                    camera.pixelWidth != observation.width || camera.pixelHeight != observation.height)
                    throw new InvalidOperationException("Camera resolution changed during review.");

                lastFrame = Time.frameCount;
                long us = Elapsed(now);
                if (state.Won && bankedUs < 0) bankedUs = us;
                finishing = request.lengthUs > 0 ? us >= request.startUs + request.lengthUs
                    : bankedUs >= 0 && us - bankedUs >= 6000000 && input.Count > input.LastTick;
                bool picture = request.movie && us >= request.startUs && (finishing || us >= nextPictureUs);
                if (picture)
                {
                    if (pendingFrame != -1) throw new IOException("Missed a movie frame.");
                    movie ??= new MovieCapture(directory, camera);
                    if (request.stereo && !stereo) stereo = StereoCapture.StartAt(camera, directory);
                    pendingFrame = lastFrame;
                    pendingCamera = camera;
                    ++observation.pictures;
                    // Target 30 pictures per second. Never invent frames after a stall.
                    long slot = (us - request.startUs) * 30 / 1000000;
                    nextPictureUs = request.startUs + ((slot + 1) * 1000000 + 29) / 30;
                }
                trace.Rendered(us, view, camera, sounds, picture);
            }
            catch (Exception error) { Fail(error); }
        }

        IEnumerator EndOfFrame()
        {
            var end = new WaitForEndOfFrame();
            while (!published && !closing)
            {
                yield return end;
                if (pendingFrame == -1) continue;
                try
                {
                    if (pendingFrame != Time.frameCount) throw new IOException("Movie frame changed.");
                    movie.Capture(pendingCamera, pendingFrame);
                    pendingFrame = -1;
                }
                catch (Exception error) { Fail(error); }
            }
        }

        void Finish()
        {
            if (stereo)
            {
                if (!stereo.Finish()) return;
                observation.sampleRate = stereo.SampleRate;
                observation.sampleFrames = stereo.Samples;
                observation.audioStartUs = Elapsed(stereo.FirstBlock);
                Destroy(stereo);
                stereo = null;
            }
            if (pendingFrame != -1 || movie != null && !movie.Finished) return;
            observation.frames = trace.Frames;
            observation.inputs = trace.Inputs;
            observation.contacts = trace.Contacts;
            trace.Dispose();
            trace = null;
            string path = Path.Combine(directory, "observation.json");
            File.WriteAllText(path + ".tmp", JsonUtility.ToJson(observation), new UTF8Encoding(false));
            File.Move(path + ".tmp", path);
            // Remain seated until the launcher has every independent observer.
            published = true;
        }

        void Fail(Exception error)
        {
            closing = true;
            UnityEngine.Debug.LogError("Voyage review failed (" + error.GetType().Name + ").");
            var player = FindAnyObjectByType<DesktopPlayer>();
            if (player) player.Exit(1);
            else Application.Quit(1);
        }

        void OnDestroy()
        {
            DesktopPlayer.RenderedSeat -= Rendered;
            if (DesktopPlayer.BeforeAdvance == BeforeAdvance) DesktopPlayer.BeforeAdvance = null;
            trace?.Dispose();
            movie?.Dispose();
            if (stereo) Destroy(stereo);
        }
    }
}
#endif
