#if UNITY_EDITOR || (!UNITY_WEBGL && (UNITY_SERVER || LABYRINTH_VALIDATION))
using System;
using System.Threading;
using Labyrinth.Contracts;
using UnityEngine;

namespace Labyrinth.Session
{
    public sealed class DedicatedServer : MonoBehaviour
    {
        readonly CancellationTokenSource stop = new CancellationTokenSource();
        DedicatedOptions options;
        DedicatedRoom room;
        DedicatedClock clock;
        bool finishing;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void StartServer()
        {
#if UNITY_EDITOR
            // The build checks the entry point via TypeCache. Edit and Play
            // Mode runs have their own test worlds and never host a room here.
#else
#if !UNITY_SERVER
            string[] args = Environment.GetCommandLineArgs();
            if (Array.IndexOf(args, "--serve") < 0) return;
            if (!Application.isBatchMode || Array.IndexOf(args, "-nographics") < 0 ||
                Array.IndexOf(args, "-noaudio") < 0 || Environment.GetEnvironmentVariable("LABYRINTH_STORE") != null)
            {
                Debug.LogError("Isolated server mode requires a headless local launch.");
                Application.Quit(1);
                return;
            }
#endif
            var entry = new GameObject("Room authority");
            DontDestroyOnLoad(entry);
            entry.AddComponent<DedicatedServer>();
#endif
        }

        async void Start()
        {
            try
            {
                var runtime = PlaySession.Runtime;
                bool hosted = Environment.GetEnvironmentVariable("LABYRINTH_STORE") != null;
                if (!hosted && Environment.GetEnvironmentVariable("LABYRINTH_SEED") != null)
                    throw new InvalidOperationException();
                options = new DedicatedOptions(Environment.GetCommandLineArgs(), hosted, runtime.AllowLoopback);
                Application.runInBackground = true;
                Application.targetFrameRate = Rules.Hz;
                Time.fixedDeltaTime = Rules.Seconds;
                if (options.Stopping) { Finish(0); return; }
                var opened = await DedicatedRoom.StartAsync(runtime, options, stop.Token);
                if (finishing) { opened.Dispose(); return; }
                room = opened;
                clock = new DedicatedClock(room.Advance);
                if (!hosted) Console.WriteLine("Labyrinth listening on " + room.Endpoint);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { Finish(0); }
            catch (Exception) { Finish(1); }
        }

        void Update()
        {
            if (finishing || options == null) return;
            if (room == null)
            {
                if (options.Stopping) stop.Cancel();
                return;
            }
            if (options.Stopping || room.Idle) { Finish(0); return; }
            try { clock.Pump(); }
            catch (Exception) { Finish(1); }
        }

        void Finish(int status, bool quit = true)
        {
            if (finishing) return;
            finishing = true;
            stop.Cancel();
            try { room?.Dispose(); }
            catch (Exception) { status = 1; }
            if (status != 0) Debug.LogError("The room could not start or continue safely.");
            if (quit) Application.Quit(status);
        }

        void OnApplicationQuit() => Finish(0, false);
        void OnDestroy() { Finish(0, false); stop.Dispose(); }
    }
}
#endif
