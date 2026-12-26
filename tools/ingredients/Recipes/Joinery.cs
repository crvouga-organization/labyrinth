using System.Collections.Generic;
using Labyrinth.Contracts;
using V = System.Numerics.Vector3;

namespace Labyrinth.Art
{
    internal sealed partial class Workshop
    {
        // Pivot the hull at the origin. The launch already uses boat space.
        // No island, survey or simulation is involved in making these parts.
        internal Workshop(bool davits = false)
        {
            var delta = new Harbor(default).Ship;
            harbor = new Harbor(new Point(-delta.X, -delta.Z), davits: davits);
        }

        internal IngredientFamily Ships()
        {
            Schooner();
            var home = new IngredientModel("schooner", 0, Take());
            Launch();
            var tender = new IngredientModel("launch", 0, Take(1));
            Quarters();
            var quarters = new IngredientModel("quarters", 0, Take());
            TractionWheel();
            var ships = new List<IngredientModel> { home, tender, quarters, new IngredientModel("traction", 0, Take(1)) };
            var yard = new Workshop(true);
            yard.Schooner();
            ships.Add(new IngredientModel("coastal", 0, yard.Take()));
            yard.DavitPair();
            ships.Add(new IngredientModel("davits", 0, yard.Take()));
            for (TenderPart part = TenderPart.Cutter; part <= TenderPart.Drums; part++)
            {
                yard.RiggingPiece(part);
                ships.Add(new IngredientModel(TenderRig.Name(part), 0, yard.Take(1)));
            }
            return new IngredientFamily(ships.ToArray());
        }

        internal IngredientFamily Joinery()
        {
            var pieces = new List<IngredientModel>();
            void Save(string name) => pieces.Add(new IngredientModel(name, 0, Take()));
            Window(V.Zero, Z, Pine, false, frameOnly: true);
            Save("casement");
            Shutter(V.Zero, X, Z, -1, Pine);
            Save("left-leaf");
            Shutter(V.Zero, X, Z, 1, Pine);
            Save("right-leaf");
            Window(V.Zero, Z, Pine, true);
            Save("shutter");
            Window(V.Zero, Z, Pine, false, true);
            Save("loft");
            Awning(V.Zero, Z, 2.4f, 1.3f, Red);
            Save("awning");
            Sign(V.Zero, Z, false);
            Save("fishmonger");
            Sign(V.Zero, Z, true);
            Save("inn");
            Produce(0);
            Save("russets");
            Produce(1);
            Save("pears");
            Produce(2);
            Save("greens");
            return new IngredientFamily(pieces.ToArray());
        }
    }
}
