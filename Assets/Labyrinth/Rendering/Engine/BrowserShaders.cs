using UnityEngine;
using UnityEngine.Rendering;

namespace Labyrinth.Rendering
{
    // WebGL links a program on its first draw. At sea that can be the
    // instant a single patch of grass comes into range. Let the driver
    // prepare these passes during room admission, one per loading frame.
    public static class BrowserShaders
    {
        static ShaderVariantCollection programs;
        static readonly int MainShadows = Shader.PropertyToID("_MainLightShadowmapTexture");

        public static bool Step()
        {
            if (!programs) programs = Make();
            if (programs.isWarmedUp) return true;

            // The district has no shadow atlas during admission. A white
            // colour texture is invalid for the WebGL comparison sampler.
            var previous = Shader.GetGlobalTexture(MainShadows);
            var depth = RenderTexture.GetTemporary(2, 2, 16, RenderTextureFormat.Shadowmap);
            try
            {
                Shader.SetGlobalTexture(MainShadows, depth);
                return programs.WarmUpProgressively(1);
            }
            finally
            {
                Shader.SetGlobalTexture(MainShadows, previous);
                RenderTexture.ReleaseTemporary(depth);
            }
        }

        static ShaderVariantCollection Make()
        {
            var list = new ShaderVariantCollection { name = "District daylight and shadows" };
            const PassType light = PassType.ScriptableRenderPipeline, shadow = PassType.ShadowCaster;
            const string sun = "_MAIN_LIGHT_SHADOWS_CASCADE", lamps = "_ADDITIONAL_LIGHTS", copies = "INSTANCING_ON";
            void Add(string name, PassType pass, params string[] keywords)
            {
                var material = Resources.Load<Material>("Labyrinth/Labyrinth" + name);
                list.Add(new ShaderVariantCollection.ShaderVariant(material.shader, pass, keywords));
            }

            // These are the linked programs first seen on approach or ashore.
            // In particular a tree can cast a solid or a cut-out shadow.
            Add("Cover", light, sun, lamps, copies);
            Add("Cover", light, sun, lamps, copies, "_TUFTS");
            Add("Mantle", light, sun, lamps);
            Add("Mantle", light, sun, lamps, "_CUT");
            Add("Mantle", shadow);
            Add("Dust", light, sun);
            Add("Fall", light);
            // The final blit has no LightMode tag. Warming it as a lit
            // pass leaves the first reduction in play to link the program.
            Add("Resolve", PassType.ScriptableRenderPipelineDefaultUnlit);
            Add("Tree", shadow, copies, "_SOLID");
            Add("Tree", shadow, copies);
            Add("Plant", light, copies);
            Add("Plant", light, sun, lamps, copies);
            Add("Plant", shadow, copies);
            Add("Rock", light, sun, lamps, copies, "_LEAVES");
            Add("Rock", shadow, copies, "_LEAVES");
            // An animal well inland can enter the sun's view while the
            // camera still sees only water and the fronts of the houses.
            Add("Animal", shadow, copies);

            // A single torch entering or leaving the frustum can change
            // the program for every wall. Prepare both sides of that change.
            Add("District", light, sun, lamps);
            Add("District", light, sun, lamps, SceneDepth.KeyOnly);
            foreach (string finish in new[] { "_PLAIN", "_PLANKS", "_IRON", "_PLASTER", "_FOLIAGE" })
            {
                Add("District", light, sun, lamps, finish);
                Add("District", light, sun, lamps, SceneDepth.KeyOnly, finish);
            }
            Add("District", shadow, "_FOLIAGE");
            Add("Ground", light, sun, lamps);
            Add("Ground", light, sun, lamps, SceneDepth.KeyOnly);
            Add("Sea", light, sun, lamps);
            // A returning crew may first see the brook while turning
            // alongside the ship. Its stones cast before they come into view.
            Add("Stream", light, sun, lamps);
            Add("Cobble", shadow);
            Add("Cobble", light, sun, lamps);
            Add("Tree", light, sun, lamps, copies, "_LAID");
            return list;
        }
    }
}
