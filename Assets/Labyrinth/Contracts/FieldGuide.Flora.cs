using System;
using static Labyrinth.Contracts.GrowthForm;
using static Labyrinth.Contracts.Rooting;

namespace Labyrinth.Contracts
{
    public static partial class FieldGuide
    {
        // A closed endpoint includes the nominal value and its LandCell decoding. For
        // example, 260 * .001f lies one float above .26f. Keep the next survey step out.
        static Tolerance Metres((int Min, int Max) cm) =>
            new(MathF.Min(cm.Min / 100f, cm.Min * .01f), MathF.Max(cm.Max / 100f, cm.Max * .01f));

        static Tolerance Gradient((int Min, int Max) percent) =>
            new(MathF.Min(percent.Min / 100f, percent.Min * 10 * .001f),
                MathF.Max(percent.Max / 100f, percent.Max * 10 * .001f));

        static Tolerance AboveSea((int Min, int Max) metres)
        {
            float SeaRelative(int m) => (100 * m + MathF.Round(Harbor.Sea * 100)) * .01f - Harbor.Sea;
            return new Tolerance(MathF.Min(metres.Min, SeaRelative(metres.Min)),
                                 MathF.Max(metres.Max, SeaRelative(metres.Max)));
        }

        static PlantSpecies Herbarium(byte id, string name, GrowthForm form, Rooting support,
            (int, int) soilCm, (int, int) fertility, (int, int) moisture, (int, int) light,
            (int, int) gradePercent, (int, int) elevation, (int, int) salt, (int, int) celsius,
            (int, int) waterCm, float height, float radius, float reach,
            byte fruit, byte seeds, byte nectar, byte leaves) => new PlantSpecies
        {
            Id = id, Name = name, Form = form, Support = support,
            Soil = Metres(soilCm), Fertility = Percent(fertility), Moisture = Percent(moisture),
            Light = Percent(light), Slope = Gradient(gradePercent), Elevation = AboveSea(elevation),
            Salt = Percent(salt), Temperature = Whole(celsius), Depth = Metres(waterCm),
            Height = height, Spread = radius, Dispersal = reach,
            Fruit = fruit, Seeds = seeds, Nectar = nectar, Leaves = leaves
        };

        // Establishment bands, adult dimensions and edible yields for one mature stand.
        // Soil cm, fertility %, moisture %, light %, grade %, metres above sea, salt %, °C, water cm.
        // Height m, crown radius m, propagule reach m, then fruit, seeds, nectar, leaves.
        static readonly PlantSpecies[] Flora =
        {
            default,

            // Deciduous banks and deep loam, evergreen slopes and warm rain forest.
            Herbarium(1, "Silverbank alder", Broadleaf, Bank | Soil | Marsh,
                (20,400), (12,100), (62,100), (38,100), (0,55), (0,180), (0,14), (5,24), (0,0),
                13, 3.8f, 48, 0, 65, 0, 138),
            Herbarium(2, "Cask oak", Broadleaf, Soil,
                (45,500), (32,100), (33,79), (34,100), (0,54), (1,190), (0,16), (7,25), (0,0),
                16, 5.2f, 20, 0, 162, 0, 168),
            Herbarium(3, "Red pear", Broadleaf, Soil | Bank,
                (27,380), (36,100), (27,70), (56,100), (0,47), (1,115), (0,13), (10,27), (0,0),
                7.5f, 3.2f, 32, 183, 18, 68, 77),
            Herbarium(4, "Flint olive", Broadleaf, Soil | Rock,
                (12,180), (8,68), (12,47), (58,100), (0,95), (1,155), (0,33), (13,34), (0,0),
                5.6f, 2.6f, 24, 92, 33, 0, 60),
            Herbarium(5, "Black laurel", Broadleaf, Soil | Litter,
                (28,440), (24,96), (49,87), (15,85), (0,68), (3,160), (0,13), (12,27), (0,0),
                11, 3.9f, 36, 95, 34, 41, 122),
            Herbarium(6, "Button fig", Broadleaf, Soil | Bank,
                (24,420), (28,100), (56,96), (36,100), (0,58), (0,110), (0,16), (18,35), (0,0),
                14, 5.8f, 56, 220, 35, 0, 146),
            Herbarium(7, "Copper buttress", Broadleaf, Soil,
                (54,520), (42,100), (65,94), (51,100), (0,39), (1,135), (0,8), (21,35), (0,0),
                26, 6.4f, 64, 0, 82, 107, 205),
            Herbarium(8, "Rain plum", Broadleaf, Soil | Litter,
                (32,400), (26,100), (69,98), (10,73), (0,62), (2,145), (0,9), (19,34), (0,0),
                9, 3.3f, 44, 151, 23, 62, 109),

            // Wind-borne seed can cross the gaps between thin pockets of upland soil.
            Herbarium(9, "Pitch pine", Conifer, Soil | Sand,
                (14,230), (6,65), (17,61), (54,100), (0,83), (0,200), (0,33), (6,26), (0,0),
                12, 2.9f, 52, 0, 98, 0, 57),
            Herbarium(10, "Fog fir", Conifer, Soil | Litter,
                (29,350), (19,91), (48,86), (21,100), (0,71), (12,275), (0,10), (2,17), (0,0),
                18, 3.5f, 48, 0, 89, 0, 93),
            Herbarium(11, "Knee pine", Conifer, Rock | Soil,
                (5,76), (2,59), (14,65), (46,100), (8,142), (38,320), (0,22), (-4,19), (0,0),
                2.8f, 2.1f, 24, 0, 62, 0, 46),
            Herbarium(12, "Blue juniper", Conifer, Rock | Soil,
                (7,125), (5,68), (10,54), (41,100), (0,121), (18,300), (0,28), (3,30), (0,0),
                4.1f, 1.8f, 32, 52, 32, 0, 39),

            // Strand, alluvial forest and shaded understory palms.
            Herbarium(13, "Raft nut palm", Palm, Sand | Bank,
                (12,380), (3,76), (29,93), (55,100), (0,38), (0,15), (8,86), (19,36), (0,0),
                12, 3.6f, 40, 98, 110, 59, 86),
            Herbarium(14, "Wine fan palm", Palm, Soil | Bank,
                (28,440), (27,100), (47,89), (47,100), (0,52), (1,95), (0,22), (17,34), (0,0),
                9, 2.7f, 36, 140, 52, 85, 91),
            Herbarium(15, "Pleated rain palm", Palm, Soil | Litter,
                (16,300), (21,100), (66,98), (6,52), (0,72), (1,140), (0,11), (20,34), (0,0),
                3.6f, 1.7f, 24, 84, 37, 42, 67),
            Herbarium(16, "Stilt mangrove", Mangrove, Sea | Marsh | Bank,
                (8,420), (0,100), (81,100), (47,100), (0,26), (-1,3), (28,100), (19,36), (0,84),
                8.4f, 3.5f, 52, 0, 41, 38, 159),
            Herbarium(17, "Honey mangrove", Mangrove, Marsh | Bank | Sand,
                (9,360), (4,100), (69,100), (40,100), (0,32), (-1,5), (15,93), (16,35), (0,31),
                5.3f, 2.8f, 40, 0, 46, 124, 127),

            // Fruiting scrub, dwarf heath and shade thickets.
            Herbarium(18, "Saltberry", Shrub, Sand | Rock | Soil,
                (5,155), (0,71), (13,63), (50,100), (0,108), (0,32), (13,94), (7,34), (0,0),
                1.4f, 1.2f, 32, 112, 24, 19, 50),
            Herbarium(19, "Hookthorn", Shrub, Soil | Rock,
                (9,220), (11,82), (14,56), (48,100), (0,102), (0,184), (0,23), (7,33), (0,0),
                2.2f, 1.6f, 28, 66, 32, 61, 54),
            Herbarium(20, "Heather bell", Shrub, Soil | Rock,
                (4,93), (1,48), (21,71), (38,100), (0,117), (30,325), (0,15), (-2,20), (0,0),
                .56f, .69f, 16, 0, 36, 114, 49),
            Herbarium(21, "Ink currant", Shrub, Soil | Litter,
                (13,255), (21,100), (41,83), (14,70), (0,65), (2,172), (0,11), (6,23), (0,0),
                1.5f, 1.1f, 32, 144, 18, 46, 70),
            Herbarium(22, "Briar rose", Shrub, Soil | Bank,
                (12,275), (23,100), (28,76), (42,100), (0,77), (0,156), (0,24), (6,29), (0,0),
                1.8f, 1.5f, 36, 96, 51, 50, 82),
            Herbarium(23, "Wax willow", Shrub, Bank | Marsh,
                (8,320), (10,96), (72,100), (35,100), (0,48), (0,172), (0,19), (4,27), (0,14),
                2.7f, 1.9f, 44, 0, 39, 78, 130),
            Herbarium(24, "Drum ginger", Shrub, Soil | Litter | Bank,
                (18,280), (29,100), (64,98), (9,68), (0,55), (0,107), (0,12), (18,35), (0,2),
                2.1f, 1.1f, 12, 37, 22, 118, 112),
            Herbarium(25, "Gold pepper", Shrub, Soil | Litter,
                (17,240), (25,100), (50,88), (17,80), (0,70), (1,165), (0,9), (16,32), (0,0),
                2.4f, 1.3f, 28, 128, 35, 59, 66),

            // Soil cm, fertility %, moisture %, light %, grade %, metres above sea, salt %, °C, water cm.
            // Height m, radius m, reach m, fruit, seeds, nectar, leaves.
            Herbarium(26, "Lantern daisy", Flower, Soil | Sand,
                (4,180), (12,79), (17,58), (58,100), (0,67), (0,110), (0,32), (8,31), (0,0),
                .42f, .21f, 24, 0, 72, 95, 35),
            Herbarium(27, "Harebell", Flower, Soil | Rock,
                (3,120), (5,64), (22,65), (31,95), (5,123), (16,265), (0,14), (2,21), (0,0),
                .24f, .14f, 16, 0, 30, 91, 19),
            Herbarium(28, "Bluff thrift", Flower, Sand | Rock,
                (1,82), (0,55), (9,65), (47,100), (0,177), (0,42), (12,96), (4,27), (0,0),
                .21f, .16f, 16, 0, 29, 74, 26),
            Herbarium(29, "Saffron flag", Flower, Marsh | Bank,
                (6,290), (9,100), (71,100), (34,100), (0,44), (0,165), (0,15), (6,29), (0,13),
                .89f, .38f, 24, 0, 54, 80, 46),
            Herbarium(30, "Milk star", Flower, Soil | Litter,
                (6,225), (21,100), (49,91), (5,46), (0,66), (1,155), (0,9), (5,23), (0,0),
                .16f, .11f, 8, 0, 22, 47, 28),
            Herbarium(31, "Moon trumpet", Flower, Soil | Bank,
                (12,340), (28,100), (39,79), (31,100), (0,64), (0,117), (0,12), (15,35), (0,0),
                .83f, .42f, 12, 0, 36, 167, 38),
            Herbarium(32, "Sun cup", Flower, Soil,
                (8,365), (23,100), (30,74), (49,100), (0,49), (0,140), (0,13), (7,30), (0,0),
                .66f, .29f, 20, 0, 91, 132, 54),
            Herbarium(33, "Rain orchid", Flower, Tree,
                (0,520), (0,100), (71,100), (13,61), (0,250), (1,147), (0,9), (19,34), (0,0),
                .34f, .22f, 48, 0, 0, 87, 18),

            // Grazing turf gives way to taller stands on deeper, moister ground.
            Herbarium(34, "Short oat", Grass, Soil | Sand,
                (4,230), (8,80), (13,54), (48,100), (0,82), (0,178), (0,29), (6,31), (0,0),
                .27f, .22f, 16, 0, 101, 0, 118),
            Herbarium(35, "Meadow bent", Grass, Soil | Bank,
                (7,400), (25,100), (31,76), (39,100), (0,55), (0,167), (0,16), (5,27), (0,0),
                .38f, .32f, 20, 0, 88, 0, 169),
            Herbarium(36, "Mist fescue", Grass, Rock | Soil,
                (2,108), (1,61), (20,75), (32,100), (0,134), (28,326), (0,18), (-3,22), (0,0),
                .18f, .20f, 12, 0, 52, 0, 84),
            Herbarium(37, "Salt couch", Grass, Sand | Bank | Marsh,
                (2,230), (0,80), (23,97), (44,100), (0,51), (-1,13), (17,100), (6,35), (0,9),
                .28f, .45f, 20, 0, 58, 0, 90),
            Herbarium(38, "Shade millet", Grass, Soil | Litter,
                (6,310), (19,100), (39,88), (12,56), (0,79), (0,163), (0,14), (12,34), (0,0),
                .48f, .26f, 16, 0, 107, 0, 103),
            Herbarium(39, "Dune spear", TallGrass, Sand,
                (5,240), (0,54), (10,66), (51,100), (0,86), (0,27), (13,91), (5,31), (0,0),
                1.12f, .51f, 28, 0, 70, 0, 68),
            Herbarium(40, "Bronze plume", TallGrass, Soil,
                (11,310), (13,85), (18,57), (60,100), (0,71), (0,148), (0,18), (14,36), (0,0),
                1.46f, .61f, 36, 0, 106, 0, 131),
            Herbarium(41, "Valley rye", TallGrass, Soil | Bank,
                (16,380), (37,100), (43,81), (51,100), (0,44), (0,120), (0,12), (7,27), (0,0),
                1.25f, .42f, 24, 0, 149, 0, 146),
            Herbarium(42, "Rain cane", TallGrass, Soil | Bank | Marsh,
                (15,400), (20,100), (59,100), (39,100), (0,47), (0,111), (0,21), (18,36), (0,7),
                2.55f, .91f, 28, 0, 82, 0, 181),

            // Fresh emergents, brackish stands and fine sedges at the water line.
            Herbarium(43, "Copper cattail", Reed, Marsh | StillWater | Bank,
                (5,360), (0,100), (79,100), (42,100), (0,31), (0,146), (0,12), (6,31), (0,54),
                1.84f, .52f, 48, 0, 107, 0, 101),
            Herbarium(44, "Piper reed", Reed, Stream | Bank | Marsh,
                (3,300), (0,100), (72,100), (30,100), (0,52), (0,180), (0,23), (6,33), (0,39),
                2.26f, .58f, 36, 0, 88, 0, 122),
            Herbarium(45, "Tide reed", Reed, Marsh | Bank | Sea,
                (3,310), (0,95), (70,100), (45,100), (0,34), (-1,7), (21,96), (8,34), (0,46),
                1.61f, .62f, 32, 0, 76, 0, 92),
            Herbarium(46, "Pool rush", Reed, StillWater | Marsh,
                (2,230), (0,85), (86,100), (28,100), (0,39), (0,170), (0,11), (5,29), (3,68),
                1.07f, .37f, 20, 0, 59, 0, 76),
            Herbarium(47, "Tussock sedge", Sedge, Marsh | Bank | Soil,
                (5,260), (6,91), (66,100), (26,100), (0,63), (0,206), (0,15), (3,27), (0,12),
                .72f, .49f, 16, 0, 82, 0, 116),
            Herbarium(48, "Brine sedge", Sedge, Marsh | Sand | Bank,
                (2,215), (0,78), (53,100), (41,100), (0,35), (-1,10), (19,100), (5,32), (0,19),
                .45f, .34f, 20, 0, 74, 0, 65),
            Herbarium(49, "Spring thread", Sedge, Bank | Stream | Rock,
                (1,136), (0,72), (61,100), (13,76), (0,127), (2,260), (0,9), (1,23), (0,8),
                .34f, .24f, 12, 0, 48, 0, 60),

            // Spore plants. The edible seed column stays empty even on fertile fronds.
            Herbarium(50, "Hart fern", Fern, Soil | Bank | Litter,
                (5,330), (12,100), (48,94), (6,59), (0,88), (0,196), (0,13), (4,27), (0,0),
                .64f, .54f, 44, 0, 0, 0, 64),
            Herbarium(51, "Fan spleenwort", Fern, Rock | Masonry,
                (0,170), (0,82), (32,88), (10,72), (0,390), (0,250), (0,25), (4,31), (0,0),
                .19f, .17f, 36, 0, 0, 0, 24),
            Herbarium(52, "Crown fern", Fern, Soil | Bank | Litter,
                (19,410), (20,100), (70,100), (8,70), (0,79), (1,165), (0,7), (17,34), (0,3),
                2.4f, 1.6f, 56, 0, 0, 0, 103),
            Herbarium(53, "Eaves fern", Fern, Tree | Rock,
                (0,520), (0,100), (59,98), (12,63), (0,320), (1,210), (0,16), (12,33), (0,0),
                .48f, .36f, 40, 0, 0, 0, 41),
            Herbarium(54, "Velvet moss", Moss, Rock | Masonry,
                (0,520), (0,100), (54,100), (3,50), (0,650), (0,290), (0,16), (0,30), (0,0),
                .035f, .27f, 20, 0, 0, 0, 12),
            Herbarium(55, "Feather moss", Moss, Litter | Tree | Rock,
                (0,520), (0,90), (56,99), (3,44), (0,180), (0,286), (0,12), (1,24), (0,0),
                .07f, .43f, 28, 0, 0, 0, 19),
            Herbarium(56, "Silver cushion", Moss, Rock | Masonry,
                (0,280), (0,81), (50,81), (17,50), (0,510), (6,324), (0,26), (-2,27), (0,0),
                .05f, .18f, 16, 0, 0, 0, 10),
            Herbarium(57, "Brook beard", Moss, Stream | Bank | Rock,
                (0,260), (0,92), (81,100), (7,50), (0,250), (1,254), (0,8), (2,23), (0,22),
                .11f, .28f, 24, 0, 0, 0, 17),

            // A clasping shoot needs an actual support even where soil and light are suitable.
            Herbarium(58, "Black ivy", Vine, Tree | Masonry,
                (2,410), (6,100), (34,89), (8,76), (0,380), (0,200), (0,20), (5,26), (0,0),
                6.2f, .9f, 24, 70, 17, 64, 83),
            Herbarium(59, "Honey rope", Vine, Tree,
                (8,360), (18,100), (44,81), (24,90), (0,100), (1,162), (0,12), (9,31), (0,0),
                5.4f, 1.1f, 24, 57, 21, 156, 70),
            Herbarium(60, "Clasp grape", Vine, Tree | Masonry,
                (6,385), (15,100), (26,73), (30,100), (0,240), (0,143), (0,23), (12,33), (0,0),
                4.7f, 1.3f, 32, 145, 39, 37, 87),
            Herbarium(61, "Rain ladder", Vine, Tree,
                (11,490), (20,100), (65,100), (6,68), (0,88), (1,145), (0,10), (19,35), (0,0),
                14, 2.1f, 44, 101, 30, 72, 108),

            // Soil cm, fertility %, moisture %, light %, grade %, metres above sea, salt %, °C, water cm.
            // Height m, radius m, reach m, fruit, seeds, nectar, leaves.
            // Lily height is the exposed flower above its floating pads. Depth limits the petiole.
            Herbarium(62, "Pearl waterlily", Lily, StillWater,
                (4,420), (0,100), (86,100), (38,100), (0,49), (0,170), (0,2), (6,26), (16,129),
                .13f, .72f, 16, 0, 70, 41, 89),
            Herbarium(63, "Rose waterlily", Lily, StillWater,
                (3,360), (0,100), (89,100), (50,100), (0,40), (0,111), (0,1), (18,35), (25,176),
                .19f, .94f, 24, 0, 92, 54, 107),
            Herbarium(64, "Amber pond lily", Lily, StillWater,
                (2,280), (0,91), (82,100), (20,82), (0,55), (0,207), (0,3), (4,23), (8,68),
                .11f, .46f, 12, 0, 46, 26, 68),
            Herbarium(65, "Ribbon pondweed", Aquatic, StillWater | Stream,
                (1,370), (0,100), (89,100), (19,100), (0,97), (0,197), (0,15), (4,31), (13,215),
                .48f, .42f, 28, 0, 54, 0, 109),
            Herbarium(66, "Shoal grass", Aquatic, Sea,
                (4,280), (0,100), (86,100), (35,100), (0,48), (-5,0), (60,100), (16,35), (14,480),
                .41f, .59f, 24, 0, 33, 0, 135),
            Herbarium(67, "Eel ribbon", Aquatic, Sea,
                (6,330), (0,100), (87,100), (24,100), (0,56), (-7,0), (38,100), (3,24), (24,650),
                .79f, .71f, 32, 0, 45, 0, 149),

            // Low herbs and water-storing specialists of the strand and rock joints.
            Herbarium(68, "Brook mint", Herb, Bank | Marsh | Soil,
                (4,280), (11,100), (63,100), (22,93), (0,65), (0,158), (0,17), (6,30), (0,5),
                .41f, .32f, 12, 0, 28, 103, 72),
            Herbarium(69, "Hazel trefoil", Herb, Soil | Sand,
                (4,340), (8,91), (19,66), (38,100), (0,70), (0,153), (0,26), (6,31), (0,0),
                .19f, .29f, 12, 0, 59, 119, 114),
            Herbarium(70, "Wood sorrel", Herb, Soil | Litter,
                (3,380), (10,100), (39,87), (5,53), (0,92), (0,237), (0,10), (3,26), (0,0),
                .12f, .18f, 8, 0, 26, 43, 41),
            Herbarium(71, "Cliff rosette", Succulent, Rock | Masonry,
                (0,56), (0,57), (3,41), (43,100), (0,410), (1,278), (0,57), (4,36), (0,0),
                .15f, .13f, 16, 0, 29, 61, 32),
            Herbarium(72, "Beach fig", Succulent, Sand | Rock,
                (1,155), (0,61), (7,52), (59,100), (0,97), (0,29), (16,98), (11,36), (0,0),
                .23f, .71f, 28, 69, 19, 78, 68),
            Herbarium(73, "Glass saltwort", Succulent, Marsh | Sand | Bank,
                (1,160), (0,88), (48,100), (55,100), (0,27), (-1,6), (34,100), (5,35), (0,14),
                .29f, .25f, 20, 0, 47, 0, 71),

            // Attached green alga. Its blades are grazeable, its holdfast needs no root bed.
            Herbarium(74, "Sea ruffle", Aquatic, Sea,
                (0,2), (0,100), (91,100), (24,100), (0,185), (-6,0), (60,100), (4,35), (9,560),
                .34f, .44f, 32, 0, 0, 0, 94),
        };
    }
}
