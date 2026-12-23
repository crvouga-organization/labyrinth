using System.Collections.Generic;
using UnityEngine;

namespace Labyrinth.Rendering
{
    // Every lamp of the scene. Whatever makes a Light hands it over here once,
    // or it lights nothing: the shaders read this list and not the pipeline's.
    internal sealed class LampLights
    {
        static readonly int Lamps = Shader.PropertyToID("_LabLamps");
        readonly List<Light> all = new List<Light>();
        readonly LampSheet sheet = new LampSheet();
        readonly Vector4[] sent = new Vector4[2 * LampSheet.Most];
        readonly System.Numerics.Vector4[] sides = new System.Numerics.Vector4[4];
        // The list outlives an island, so the first frame of the next one clears it.
        bool burning = true;

        public Light Kindle(Light lamp)
        {
            all.Add(lamp);
            return lamp;
        }

        // After everybody has taken their place for this frame, so that a lamp in
        // the hand lights where it is. open: how far the eye has opened. By day it
        // sees no lamp, as in LampLight, and then none is looked for.
        public void Show(Camera camera, Skyline land, float open)
        {
            var eye = camera.transform.position;
            sheet.Begin(new System.Numerics.Vector3(eye.x, eye.y, eye.z));
            if (open > .3f)
            {
                ForestView.Sides(camera, sides);
                for (int i = 0; i < all.Count; i++)
                {
                    var lamp = all[i];
                    if (!lamp || !lamp.isActiveAndEnabled) continue;
                    var at = lamp.transform.position;
                    var light = lamp.color.linear * lamp.intensity;
                    sheet.Add(new System.Numerics.Vector3(at.x, at.y, at.z), lamp.range,
                              new System.Numerics.Vector3(light.r, light.g, light.b), sides, land);
                }
            }
            sheet.End();
            if (sheet.Count == 0 && !burning) return;
            burning = sheet.Count > 0;
            LitPrograms.Burning(burning);
            for (int i = 0; i < sent.Length; i++)
            {
                var one = sheet.Lamps[i];
                sent[i] = new Vector4(one.X, one.Y, one.Z, one.W);
            }
            Shader.SetGlobalVectorArray(Lamps, sent);
        }
    }
}
