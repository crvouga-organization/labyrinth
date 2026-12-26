using System;
using System.Linq;
using System.Numerics;
using Labyrinth.Art;
using Labyrinth.Contracts;
using Labyrinth.Rendering;
using V = System.Numerics.Vector3;
using M = System.Numerics.Matrix4x4;

namespace Studio {
internal static partial class Shot {
  // Ship studies use the real launch phase in ticks. An ordinary camera
  // still shows the vessel at rest. Only phase= starts a moving passage.
  static (BoatPose pose, Ride ride) TenderAt(string[] plan, float seconds) {
    var arg = plan.Skip(5).FirstOrDefault(x => x.StartsWith("phase="));
    float t = arg == null ? Phase : Math.Min(2*H.Crossing,float.Parse(arg.Substring(6))+seconds*Rules.Hz);
    var pose = H.Passage(t);
    float wet = plan.Length > 6 && float.TryParse(plan[6],out float rain) ? rain : 0;
    float clock = float.Parse(Environment.GetEnvironmentVariable("SECONDS_AT") ?? "43.1")+seconds;
    return (pose,Waters.For(S).Aboard(H,pose,clock,wet));
  }

  static void DeckCamera(string[] plan, float seconds, FrameFacts facts, ref V eye, ref V look) {
    var (pose,ride) = TenderAt(plan,seconds);
    var boat = TenderRig.Frame(TenderPart.Cutter,H,pose,ride);
    facts?.ShelterLaunch(pose,boat);
    string follow = plan.Skip(5).FirstOrDefault(x => x.StartsWith("follow="));
    if (follow == null) return;
    var start = H.Passage(Phase);
    V Aboard(V p) {
      var q = start.Local(new Point(p.X,p.Z));
      return boat.Position(new V(q.X,p.Y-start.Sole,q.Z));
    }
    if (follow == "follow=eye" || follow == "follow=both") eye = Aboard(eye);
    if (follow == "follow=look" || follow == "follow=both") look = Aboard(look);
  }

  // The ferrying mechanism has many more faces than a wheel. Write the
  // geometry only once, followed by position and normal matrices per picture.
  static void MovingTender(Pack pack, Chunk chunk, DistrictCorner[] corners) {
    long[] motion = new long[Plans.Length];
    for (int cam = 0; cam < Plans.Length; cam++) {
      var (pictures,rate) = Film(cam);
      var poses = new M[pictures*2];
      for (int k = 0; k < pictures; k++) {
        var (pose,ride) = TenderAt(Plans[cam],k/rate);
        var body = TenderRig.Frame(chunk.Davit,H,pose,ride);
        M rotation = M.CreateFromQuaternion(body.Turn);
        poses[2*k] = M.CreateScale(body.Scale)*rotation*M.CreateTranslation(body.At);
        poses[2*k+1] = M.CreateScale(V.One/body.Scale)*rotation;
      }
      motion[cam] = pack.Put(poses);
    }
    pack.Mesh("tender "+TenderRig.Name(chunk.Davit), "corner", corners, chunk.Indices,
      default,default,"District.District","opaque",chunk.CastsShadow ? "District.Shadows" : null,
      everywhere:true,at:$"\"motion\":[{string.Join(",", motion)}]");
  }
}}
