using System.Collections.Generic;
using Labyrinth.Contracts;
using UnityEngine;
using UnityEngine.Rendering;

namespace Labyrinth.Rendering
{
    // WebGL links a program on its first draw. At sea that can be the
    // instant a single patch of grass comes into range. Let the driver
    // prepare these passes during room admission, one per loading frame.
    public static class BrowserShaders
    {
        static ShaderVariantCollection common, bare, covered;
        static readonly int MainShadows = Shader.PropertyToID("_MainLightShadowmapTexture");
        const PassType light = PassType.ScriptableRenderPipeline, shadow = PassType.ShadowCaster;
        const string sun = "_MAIN_LIGHT_SHADOWS_CASCADE", lamps = "_ADDITIONAL_LIGHTS", copies = "INSTANCING_ON";

        // We can start these before the room tells us which island it owns.
        public static bool Step()
        {
            if (!common)
            {
                common = Make();
                SceneResolve.WarmUp();
                return false;
            }
            return Warm(common);
        }

        // Keep both collections across voyages, but only link the finishes
        // used by this island. A change of weather cannot change that set.
        public static bool Step(RunPlan plan)
        {
            if (!Step()) return false;
            bool deposits = plan != null && FrameFacts.Deposits(Themes.Card(plan.Theme));
            ref var surfaces = ref (deposits ? ref covered : ref bare);
            if (!surfaces) surfaces = Surfaces(deposits);
            return Warm(surfaces);
        }

        static bool Warm(ShaderVariantCollection programs)
        {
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

        static ShaderVariantCollection Surfaces(bool deposits)
        {
            var list = new ShaderVariantCollection { name = deposits ? "Snow or ash" : "Uncovered surfaces" };
            void Add(string name, string finish = null)
            {
                var material = Resources.Load<Material>("Labyrinth/Labyrinth" + name);
                var keys = new List<string> { sun, lamps };
                if (finish != null) keys.Add(finish);
                if (!deposits) keys.Add(SceneDepth.NoDeposits);
                // A single torch entering or leaving the frustum can change
                // the program for every wall. Prepare both sides of that change.
                list.Add(new ShaderVariantCollection.ShaderVariant(material.shader, light, keys.ToArray()));
                keys.Add(SceneDepth.KeyOnly);
                list.Add(new ShaderVariantCollection.ShaderVariant(material.shader, light, keys.ToArray()));
            }
            Add("District");
            foreach (string finish in new[] { "_PLAIN", "_PLANKS", "_IRON", "_PLASTER", "_PAINTED", "_CLOTH", "_FOLIAGE" })
                Add("District", finish);
            Add("Ground");
            return list;
        }

        static ShaderVariantCollection Make()
        {
            var list = new ShaderVariantCollection { name = "District daylight and shadows" };
            void Add(string name, PassType pass, params string[] keywords)
            {
                var material = Resources.Load<Material>("Labyrinth/Labyrinth" + name);
                list.Add(new ShaderVariantCollection.ShaderVariant(material.shader, pass, keywords));
            }

            // A cold first deck frame can otherwise link all of these
            // together, after the loading page has given up the camera.
            // Crowd makes its own material from the shared skinning shader.
            var people = Resources.Load<Shader>("LabyrinthPeople");
            list.Add(new ShaderVariantCollection.ShaderVariant(people, light, sun, lamps));
            list.Add(new ShaderVariantCollection.ShaderVariant(people, shadow));
            Add("Animal", light, sun, lamps, copies);
            Add("FarTree", light, sun);
            Add("FarTree", shadow);
            Add("Rock", light, sun, lamps, copies);
            Add("Rock", shadow, copies);
            Add("Spray", light, sun);
            Add("District", shadow);
            Add("Ground", shadow);

            // These are the linked programs first seen on approach or ashore.
            // In particular a tree can cast a solid or a cut-out shadow.
            Add("Cover", light, sun, lamps, copies);
            Add("Cover", light, sun, lamps, copies, "_TUFTS");
            Add("Mantle", light, sun, lamps);
            Add("Mantle", light, sun, lamps, "_CUT");
            Add("Mantle", shadow);
            Add("Dust", light, sun);
            Add("Fall", light);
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

            Add("District", shadow, "_FOLIAGE");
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
