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

        public static bool Step()
        {
            if (!programs) programs = Make();
            return programs.isWarmedUp || programs.WarmUpProgressively(1);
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
            Add("Tree", shadow, copies, "_SOLID");
            Add("Tree", shadow, copies);
            Add("Plant", light, sun, lamps, copies);
            Add("Plant", shadow, copies);
            Add("Rock", light, sun, lamps, copies, "_LEAVES");
            Add("Rock", shadow, copies, "_LEAVES");

            // Spread the large programs in the first frame over the same wait.
            Add("District", light, sun, lamps);
            Add("District", light, sun, lamps, "_PLAIN");
            Add("District", light, sun, lamps, "_PLANKS");
            Add("District", light, sun, lamps, "_IRON");
            Add("District", light, sun, lamps, "_PLASTER");
            Add("Ground", light, sun, lamps);
            Add("Sea", light, sun, lamps);
            Add("Tree", light, sun, lamps, copies, "_LAID");
            return list;
        }
    }
}
