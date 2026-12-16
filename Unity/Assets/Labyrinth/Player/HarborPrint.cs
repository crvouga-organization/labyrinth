using System;

namespace Labyrinth.Player
{
    // Original two-masted cutter print for the title page. Flat ink shapes,
    // in a 1280 x 720 design space. This is independent of the playable chart.
    internal abstract class HarborPrint
    {
        protected abstract void Path(uint ink, float stroke, params float[] points);
        protected abstract void Disc(uint ink, float x, float y, float radius);

        const uint Indigo = 0x244556, Copper = 0x398c80, Gold = 0xf4ac50, Linen = 0xffe3a2;
        const uint Deep = 0x102f3c, Pine = 0x1b5058, Hull = 0x153b49, Teak = 0x955332;

        public void Draw()
        {
            Path(0x589999, 0, -2000,-1500, 3000,-1500, 3000,390, -2000,390);
            Path(0x78b4ad, 0, -2000,212, 765,141, 997,127, 1115,135, 3000,50, 3000,393, -2000,393);
            Path(0xb8cdaa, 0, -2000,329, 516,228, 830,210, 974,196, 1170,203, 3000,186, 3000,404, -2000,404);
            Path(0xe8c697, 0, -2000,358, 650,270, 878,248, 1224,241, 1750,231, 1750,409, -2000,409);
            Path(0xf0b97e, 0, -2000,374, 700,317, 1073,293, 1620,297, 1620,409, -2000,409);
            Disc(0xffcf79, 878, 225, 83);
            Disc(Linen, 878, 225, 72);
            Disc(0xffefba, 878, 225, 64);
            Path(0xf7db9e, 0, 537,221, 677,204, 696,196, 746,201, 760,208, 838,216, 750,214);
            Path(0xf9c581, 0, 890,255, 992,245, 1023,247, 1074,255);
            Path(0x96bfaf, 0, 939,121, 1067,103, 1119,80, 1200,73, 1265,88, 1354,85, 1234,108);
            Path(0xc5d4b8, 0, 985,119, 1111,104, 1196,105);
            Path(0x76acab, 0, 556,135, 620,127, 642,116, 690,111, 741,125, 793,128);

            // Broken profiles in haze, then the sheltered port.
            Path(0x819e95, 0, -2000,362, 510,301, 600,258, 636,263, 690,243, 711,245, 745,269, 794,286,
                803,295, 867,310, 889,324, 940,318, 976,284, 1033,272, 1105,244, 1205,214, 1320,223, 1320,409, -2000,409);
            Path(0x567f7d, 0, -2000,384, 604,304, 660,277, 723,304, 771,318, 838,352, 902,369,
                1002,324, 1080,314, 1140,276, 1194,272, 1222,257, 1320,271, 1320,416, -2000,416);
            Path(0x35666a, 0, -2000,394, 531,341, 586,310, 659,320, 695,317, 726,333, 774,338, 821,363,
                877,382, 1021,365, 1160,318, 1233,325, 1300,287, 1600,285, 1600,417, -2000,417);
            Path(Indigo, 0, -2000,404, 690,350, 779,371, 817,391, 924,398, 1078,374, 1221,346,
                1350,289, 1600,236, 1600,416, -2000,416);
            for (int i = 0; i < 18; ++i)
            {
                float x = 603 + i*11, y = 379 - MathF.Sin(i*0.24f)*13;
                float r = 6 + (i*7 % 11);
                Path(i % 3 == 0 ? Pine : Hull, 0, x-r,y, x-5,y-r, x-2,y-r*2.5f, x+5,y-r*1.5f, x+r,y+6);
            }
            Cottage(594,365,1); Cottage(615,370,2); Cottage(639,353,3); Cottage(660,358,2);
            Cottage(674,371,4); Cottage(692,385,1); Cottage(709,377,6); Cottage(726,379,5);
            Cottage(771,384,7); Cottage(794,392,8);
            Lighthouse(751, 377);
            Path(Pine, 0, -2000,403, 658,382, 718,390, 742,373, 779,380, 797,394, 874,403, -2000,413);
            Water();
            Cutter();
            Swift(772, 166, 0.72f);
            Swift(809, 139, 1);
            Swift(1004, 199, 0.47f);
        }

        void Cottage(float x, float y, int i)
        {
            Path(i % 2 == 0 ? 0xdaa568u : 0xf5d392u, 0, x,y, x,y-13, x+8,y-19, x+16,y-13, x+16,y);
            Path(Indigo, 0, x+15,y, x+15,y-13, x+26,y-13, x+26,y);
            Path(i % 3 == 0 ? Teak : Hull, 0, x-3,y-11, x+7,y-22, x+21,y-22, x+31,y-11, x+15,y-11, x+7,y-18);
            Path(Teak, 2, x+7,y-8, x+7,y-4);
            if (i % 3 == 1) Path(Linen, 2, x+21,y-9, x+21,y-5);
        }

        void Lighthouse(float x, float y)
        {
            Path(Linen, 0, x-12,y, x-6,y-62, x+6,y-62, x+15,y);
            Path(Teak, 0, x-12,y, x-6,y-62, x+1,y-62, x-2,y);
            Path(Indigo, 0, x-9,y-61, x-13,y-68, x+13,y-68, x+8,y-61);
            Path(Gold, 0, x-6,y-68, x-6,y-80, x+6,y-80, x+6,y-68);
            Path(Hull, 0, x-10,y-79, x,y-89, x+11,y-79);
            Path(Hull, 2, x,y-85, x,y-99);
            Path(Hull, 2, x+3,y-46, x+3,y-40);
        }

        void Water()
        {
            Path(Copper, 0, -2000,404, 3000,404, 3000,2300, -2000,2300);
            Path(0x296670, 0, -2000,512, 775,487, 1040,500, 1320,461, 3000,494, 3000,2300, -2000,2300);
            Path(Pine, 0, -2000,630, 749,592, 986,603, 1220,536, 3000,480, 3000,2300, -2000,2300);
            Path(Indigo, 0, -2000,728, 741,656, 1077,681, 1357,581, 3000,519, 3000,2300, -2000,2300);
            // Light scatters into successively wider, more broken reflections.
            for (int i = 0; i < 28; ++i)
            {
                float y = 404 + i * (2 + i * 0.22f);
                float x = 875 - i * 1.1f + MathF.Sin(i * 2.63f) * (11 + i * 1.9f);
                float reach = 18 + MathF.Sin(0.51f + i * 1.14f) * 11 + i * 1.25f;
                Path(i < 4 ? Linen : i % 3 == 1 ? 0xffcc75u : 0xeeab69u, 0,
                    x-reach,y, x+reach,y-1, x+6,y+1+i*0.13f);
            }
            for (int i = 0; i < 49; ++i)
            {
                float x = 553 + (i * 193 % 792), y = 410 + (i * i * 17 % 294);
                float r = 6 + i % 21;
                Path(i % 2 == 0 ? 0x6faf9eu : 0x3c8887u, 0, x-r,y, x+r,y-2, x,y+1);
            }
        }

        void Cutter()
        {
            Path(Deep, 0, 865,529, 955,526, 1147,524, 1250,535, 1147,542, 1199,549, 1004,543, 908,537);
            Path(Pine, 0, 877,551, 950,545, 1107,555, 1179,551, 1079,564);
            Path(Deep, 3, 845,461, 968,485, 1201,476);
            Path(Hull, 1.7f, 858,463, 1062,175, 1154,467);
            Path(Hull, 1.7f, 918,475, 1062,175, 1144,258, 1232,470);
            Path(Hull, 1.7f, 943,470, 1144,258, 1170,477);
            Path(Teak, 5, 1060,471, 1062,167);
            Path(Deep, 3, 1058,474, 1060,162);
            Path(Deep, 5, 1145,472, 1144,242);
            Path(Gold, 0, 1061,171, 1029,174, 996,164, 1018,181, 1009,191, 1041,188, 1061,181);
            Path(Teak, 0, 1144,246, 1105,248, 1124,257, 1144,255);
            Path(0xd88846, 0, 1047,218, 989,289, 937,377, 911,441, 1038,447, 1054,405);
            Path(Linen, 0, 1047,218, 993,304, 958,395, 953,434, 1043,441, 1038,373);
            Path(0xf9c776, 0, 1047,218, 1027,326, 1016,402, 1043,441, 1037,378);
            // A stitched, broken sun on the mainsail, repeated by the imprint.
            for (int i = 0; i < 12; ++i)
            {
                float a = i * MathF.PI / 6, x = MathF.Cos(a), y = MathF.Sin(a);
                float r = i % 3 == 0 ? 21 : 15;
                Path(0xc77a43, 0, 1001+x*8-y*2,364+y*8+x*2, 1001+x*r,364+y*r, 1001+x*8+y*2,364+y*8-x*2);
            }
            Disc(0xc77a43,1001,364,5);
            Path(Teak, 1.3f, 1031,259, 1001,327, 971,423);
            Path(0xffedb7, 0, 1029,223, 938,344, 890,438, 932,397, 962,323);
            Path(Gold, 0, 1070,249, 1114,304, 1130,387, 1125,426, 1072,416);
            Path(0xffd78a, 0, 1069,254, 1094,317, 1110,414, 1075,409);
            Path(0xda7845, 0, 1152,294, 1192,357, 1224,436, 1160,421);
            Path(0xf0a352, 0, 1153,306, 1188,384, 1195,409, 1159,417);
            Path(Hull, 3, 909,447, 1062,454, 1135,433);
            Path(Teak, 1.5f, 892,437, 870,463, 918,477);
            Path(Hull, 1.5f, 1064,202, 1226,435, 1215,469);
            Path(Hull, 2, 918,451, 945,481, 1127,479, 1123,437);
            Path(Teak, 4, 1140,421, 1235,444);
            Path(Deep, 0, 1099,484, 1104,453, 1160,448, 1186,463, 1189,492);
            Path(0xe5a95c, 3, 1103,453, 1163,448, 1187,461);
            for (int i = 0; i < 4; ++i) Path(Gold, 4, 1115+i*13,461, 1115+i*13,469);
            Path(Deep, 0, 884,467, 949,474, 1081,481, 1197,470, 1180,514, 1150,528, 970,529, 929,511);
            Path(Teak, 0, 906,480, 1047,491, 1191,478, 1185,500, 1094,509, 944,505);
            Path(Gold, 3, 887,469, 1018,482, 1194,471);
            Path(Linen, 2, 909,483, 1045,495, 1188,482);
            for (int i = 0; i < 9; ++i) Disc(Hull, 965 + i * 24, 499 - MathF.Abs(i-4)*0.6f, 3.4f);
            Path(Linen, 2, 902,530, 975,528, 1049,531);
        }

        void Swift(float x, float y, float size) =>
            Path(Hull, 0, x-23*size,y-6*size, x-8*size,y-5*size, x,y,
                 x+9*size,y-10*size, x+23*size,y-15*size, x+12*size,y-8*size, x,y+5*size, x-9*size,y-2*size);
    }
}
