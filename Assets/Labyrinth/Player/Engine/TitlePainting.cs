using UnityEngine;
using UnityEngine.UIElements;

namespace Labyrinth.Player
{
    internal sealed class TitlePainting : HarborPrint
    {
        readonly Painter2D brush;
        readonly float scale;
        readonly Vector2 origin;

        public static void Paint(MeshGenerationContext context)
        {
            var area = context.visualElement.contentRect;
            if (area.width < 1 || area.height < 1) return;
            var print = new TitlePainting(context.painter2D, area);
            print.Draw();
            print.Wash(area);
        }

        TitlePainting(Painter2D brush, Rect area)
        {
            this.brush = brush;
            scale = Mathf.Min(area.height / 720, (area.width - 470) / 810);
            origin = new Vector2(area.xMax - 1280 * scale, area.center.y - 360 * scale);
        }

        static Color Ink(uint rgb, byte opacity = 255) =>
            new Color32((byte)(rgb >> 16), (byte)((rgb >> 8) & 255), (byte)(rgb & 255), opacity);

        protected override void Path(uint ink, float stroke, params float[] points)
        {
            Vector2 At(int i) => origin + new Vector2(points[i], points[i + 1]) * scale;
            brush.BeginPath();
            brush.MoveTo(At(0));
            for (int i = 2; i < points.Length; i += 2) brush.LineTo(At(i));
            if (stroke > 0)
            {
                brush.strokeColor = Ink(ink);
                brush.lineWidth = stroke * scale;
                brush.Stroke();
            }
            else
            {
                brush.ClosePath();
                brush.fillColor = Ink(ink);
                brush.Fill();
            }
        }

        protected override void Disc(uint ink, float x, float y, float radius)
        {
            brush.BeginPath();
            brush.Arc(origin + new Vector2(x, y) * scale, radius * scale, Angle.Degrees(0), Angle.Degrees(360));
            brush.fillColor = Ink(ink);
            brush.Fill();
        }

        void Wash(Rect area)
        {
            // A soft edge keeps the menu readable even on a narrow window.
            float end = Mathf.Max(545, area.width * 0.42f);
            for (int i = 0; i <= 32; ++i)
            {
                float x = end + i * 7;
                float left = i == 0 ? 0 : x - 7.5f;
                brush.BeginPath();
                brush.MoveTo(new Vector2(left, 0));
                brush.LineTo(new Vector2(x, 0));
                brush.LineTo(new Vector2(x - 46, area.height));
                brush.LineTo(new Vector2(left - 46, area.height));
                brush.ClosePath();
                brush.fillColor = Ink(0x102f3c, (byte)(250 * (1 - Mathf.SmoothStep(0, 1, i / 32f))));
                brush.Fill();
            }
        }

        public static void Sun(MeshGenerationContext context)
        {
            var brush = context.painter2D;
            Vector2 center = context.visualElement.contentRect.center;
            brush.fillColor = Ink(0xf4ac50);
            for (int i = 0; i < 12; ++i)
            {
                float angle = i * Mathf.PI / 6;
                Vector2 ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 cross = new Vector2(-ray.y, ray.x);
                brush.BeginPath();
                brush.MoveTo(center + ray * 5 - cross * 1.2f);
                brush.LineTo(center + ray * (i % 3 == 0 ? 15 : 10));
                brush.LineTo(center + ray * 5 + cross * 1.2f);
                brush.ClosePath();
                brush.Fill();
            }
            brush.BeginPath();
            brush.Arc(center, 3, Angle.Degrees(0), Angle.Degrees(360));
            brush.Fill();
        }
    }
}
