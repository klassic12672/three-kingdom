using Godot;
using Simulation.Core;

namespace Game.Presentation;

public partial class CampaignMapView
{
    // Each silhouette is drawn in a 64-unit square. Only the pennant uses the
    // current map mode's colour, supplied by the observer-filtered map view.
    private void DrawLandmark(RouteStopType type, Vector2 center, float size, Color accent, bool emphasized)
    {
        LandmarkPainter painter = new(this, center, size / 64f, emphasized);
        painter.LandmarkDraw(type, accent);
    }

    private readonly struct LandmarkPainter(CampaignMapView canvas, Vector2 center, float scale, bool emphasized)
    {
        private static readonly Color Ink = new("#212825");
        private static readonly Color Ivory = new("#ffedbf");
        private static readonly Color Clay = new("#b45132");
        private static readonly Color Stone = new("#d7b681");
        private static readonly Color Shadow = new("#765940");
        private static readonly Color Tile = new("#26484c");
        private static readonly Color Bronze = new("#dd9c49");
        private static readonly Color Foam = new("#c4eddd");

        public void LandmarkDraw(RouteStopType type, Color accent)
        {
            canvas.DrawEllipse(center + new Vector2(1, 18) * scale, 30 * scale, 8 * scale,
                new Color(0.1f, 0.12f, 0.1f, 0.32f), true, -1, true);
            switch (type)
            {
                case RouteStopType.Settlement:
                    LandmarkPennant(11, -28, accent);
                    LandmarkCity();
                    break;
                case RouteStopType.Gate:
                    LandmarkPennant(12, -28, accent);
                    LandmarkGate();
                    break;
                case RouteStopType.Fort:
                    LandmarkPennant(9, -28, accent);
                    LandmarkFort();
                    break;
                case RouteStopType.Depot:
                    LandmarkPennant(4, -28, accent);
                    LandmarkGranary(-12, -4);
                    LandmarkGranary(10, 4);
                    break;
                case RouteStopType.Pass:
                    LandmarkPass();
                    LandmarkPennant(-1, -27, accent);
                    break;
                case RouteStopType.Port:
                case RouteStopType.Ferry:
                    LandmarkBoat(type == RouteStopType.Port, accent);
                    break;
                default:
                    LandmarkPennant(-4, -23, accent);
                    LandmarkShape(Stone, new(-15, 17), new(0, 9), new(15, 17), new(0, 25));
                    break;
            }
        }

        private void LandmarkPennant(float x, float y, Color accent)
        {
            LandmarkStroke(Ink, 2.4f, new(x, 6), new(x, y));
            LandmarkStroke(Bronze, 1, new(x - 0.4f, 5), new(x - 0.4f, y));
            LandmarkShape(accent, new(x, y + 1), new(x + 8, y), new(x + 19, y + 2),
                new(x + 15, y + 7), new(x + 19, y + 13), new(x + 8, y + 11), new(x, y + 12));
            LandmarkStroke(Ivory, 1, new(x + 2, y + 2), new(x + 8, y + 1), new(x + 16, y + 3));
            canvas.DrawCircle(center + new Vector2(x, y) * scale, 1.6f * scale, Bronze, true, -1, true);
        }

        private void LandmarkCity()
        {
            // The near curtain partly conceals the palace and its flanking towers.
            LandmarkShape(Shadow, new(-29, 5), new(-9, -5), new(28, 2), new(28, 14), new(-26, 14));
            LandmarkHall(-4, -6, 13, 6);
            LandmarkHall(-4, 10, 22, 10);
            LandmarkHall(-22, 12, 10, 7);
            LandmarkHall(21, 12, 10, 8);
            LandmarkShape(Shadow, new(9, 11), new(29, 4), new(30, 18), new(9, 26));
            LandmarkShape(Stone, new(-29, 5), new(9, 11), new(9, 26), new(-30, 19));
            LandmarkStroke(Ivory, 2, new(-28, 7), new(9, 13), new(27, 6));
            for (int i = 0; i < 5; i++)
            {
                Vector2 point = new(-25 + 7 * i, 10 + i);
                LandmarkStroke(Shadow, 2, point, point + new Vector2(0, 3));
            }
            LandmarkShape(Ink, new(-13, 22), new(-12, 14), new(-9, 12), new(-5, 13),
                new(-3, 16), new(-3, 24));
            LandmarkRoof(-8, 12, 10);
            LandmarkStroke(Bronze, 1.5f, new(-11, 21), new(-11, 16), new(-6, 16));
        }

        private void LandmarkGate()
        {
            LandmarkShape(Stone, new(-30, 22), new(-23, -1), new(22, -1), new(30, 22));
            LandmarkShape(Shadow, new(15, 1), new(22, -1), new(30, 22), new(21, 22));
            LandmarkShape(Ink, new(-12, 22), new(-10, 6), new(10, 6), new(12, 22));
            LandmarkShape(Clay, new(-16, 22), new(-14, 0), new(14, 0), new(16, 22),
                new(10, 22), new(9, 7), new(-9, 7), new(-10, 22));
            LandmarkStroke(Ivory, 2, new(-13, 20), new(-12, 5), new(12, 5));
            LandmarkHall(0, 0, 28, 9);
            LandmarkShape(Stone, new(-6, 18), new(5, 18), new(12, 26), new(-16, 26));
        }

        private void LandmarkFort()
        {
            LandmarkShape(Stone, new(-15, 7), new(-11, -14), new(10, -14), new(16, 7));
            LandmarkStroke(Ink, 3, new(-14, -12), new(13, -12));
            for (int i = -10; i <= 10; i += 5)
            {
                LandmarkStroke(Ink, 3, new(i, -11), new(i, -16));
            }
            LandmarkStroke(Ink, 5, new(-5, -6), new(5, -6));
            LandmarkShape(Shadow, new(9, 6), new(23, -1), new(29, 17), new(10, 25));
            LandmarkShape(Stone, new(-22, 1), new(9, 6), new(10, 25), new(-28, 19));
            LandmarkStroke(Ink, 5, new(-23, 0), new(9, 5), new(24, -2));
            for (int i = 0; i < 5; i++)
            {
                Vector2 point = new(-21 + 7 * i, i);
                LandmarkStroke(Ink, 4, point, point - new Vector2(0, 5));
                LandmarkStroke(Ivory, 2, point - new Vector2(0, 1), point - new Vector2(0, 4));
                LandmarkStroke(Shadow, 2, point + new Vector2(1, 6), point + new Vector2(1, 11));
            }
            LandmarkStroke(Ivory, 2, new(-22, 1), new(9, 6), new(23, -1));
        }

        private void LandmarkHall(float x, float y, float halfWidth, float height)
        {
            float side = halfWidth * 0.66f;
            LandmarkShape(Clay, new(x - side, y), new(x - side, y - height),
                new(x + side, y - height), new(x + side, y));
            for (int i = -1; i <= 1; i++)
            {
                float post = x + i * side * 0.64f;
                LandmarkStroke(Ivory, 1.6f, new(post, y - height + 1), new(post, y - 1));
            }
            LandmarkRoof(x, y - height, halfWidth);
        }

        private void LandmarkRoof(float x, float y, float w)
        {
            float h = 3 + w * 0.34f;
            float ridge = w * 0.43f;
            LandmarkShape(Tile, new(x - w, y - 3), new(x - 0.72f * w, y - 4),
                new(x - ridge, y - h), new(x + ridge, y - h), new(x + 0.72f * w, y - 4),
                new(x + w, y - 3), new(x + w * 0.77f, y + 1), new(x - w * 0.77f, y + 1));
            LandmarkStroke(Bronze, 1.5f, new(x - ridge - 1, y - h - 1), new(x + ridge + 1, y - h - 1));
            LandmarkStroke(Ivory, 1, new(x - w, y - 3), new(x - w * 0.55f, y - 1),
                new(x + w * 0.55f, y - 1), new(x + w, y - 3));
            if (w >= 18)
            {
                for (int i = -2; i <= 2; i++)
                {
                    LandmarkStroke(new Color("#69908c"), 1, new(x + i * w * 0.17f, y - h + 1),
                        new(x + i * w * 0.28f, y - 3));
                }
            }
        }

        private void LandmarkGranary(float x, float y)
        {
            LandmarkShape(Stone, new(x - 13, y - 1), new(x + 13, y - 1),
                new(x + 11, y + 18), new(x, y + 20), new(x - 11, y + 18));
            LandmarkShape(Shadow, new(x + 5, y + 1), new(x + 13, y - 1), new(x + 11, y + 18), new(x + 5, y + 19));
            LandmarkStroke(Shadow, 2, new(x - 11, y + 11), new(x + 11, y + 11));
            LandmarkShape(Ink, new(x - 6, y + 18), new(x - 6, y + 7), new(x, y + 7), new(x, y + 19));
            LandmarkShape(Clay, new(x - 17, y + 1), new(x, y - 15), new(x + 17, y + 1), new(x, y + 4));
            LandmarkStroke(Bronze, 2, new(x - 13, y), new(x - 1, y - 12), new(x - 4, y));
            LandmarkStroke(Ivory, 1, new(x - 15, y + 1), new(x, y + 3), new(x + 14, y + 1));
        }

        private void LandmarkPass()
        {
            LandmarkShape(Tile, new(-32, 19), new(-20, -14), new(-15, -20), new(-7, 2), new(0, 14),
                new(14, -11), new(21, -6), new(31, 19), new(3, 25));
            LandmarkShape(new Color("#869879"), new(-32, 19), new(-20, -14), new(-15, -20),
                new(-16, -1), new(-21, 3), new(-19, 8));
            LandmarkStroke(Ivory, 2, new(-29, 12), new(-19, -13), new(-16, -16), new(-16, -8));
            LandmarkStroke(Ivory, 2, new(5, 9), new(14, -9), new(17, 2));
            LandmarkStroke(Bronze, 5, new(-7, 24), new(9, 19), new(-5, 14), new(0, 9));
            LandmarkStroke(Ivory, 2, new(-7, 24), new(9, 19), new(-5, 14), new(0, 9));
        }

        private void LandmarkBoat(bool port, Color accent)
        {
            float mast = port ? 10 : -5;
            float stern = port ? -10 : -28;
            LandmarkStroke(Tile, 5, new(-29, 18), new(-14, 20), new(5, 18), new(26, 19));
            LandmarkStroke(Foam, 1.8f, new(-28, 18), new(-14, 19), new(5, 17), new(25, 18));
            LandmarkStroke(Tile, 3, new(-11, 24), new(1, 23), new(17, 24));
            if (port)
            {
                LandmarkStroke(Ink, 4, new(-24, 18), new(-24, 2), new(-9, 2), new(-9, 18));
                LandmarkStroke(Shadow, 5, new(-30, 9), new(0, 9));
                LandmarkHall(-17, 5, 15, 9);
            }

            LandmarkPennant(mast, -28, accent);
            LandmarkShape(Ivory, new(mast - 1, -23), new(mast - 1, 6), new(mast - 18, 4),
                new(mast - 16, -4), new(mast - 10, -15));
            LandmarkStroke(Shadow, 1.4f, new(mast - 13, -9), new(mast - 2, -11));
            LandmarkStroke(Shadow, 1.4f, new(mast - 16, -2), new(mast - 2, -3));
            LandmarkStroke(Ink, 1.2f, new(mast, -17), new(24, 8));
            LandmarkShape(Clay, new(stern, 4), new(stern + 6, 8), new(16, 8),
                new(30, 2), new(25, 11), new(18, 16), new(stern + 6, 16));
            LandmarkStroke(Bronze, 2, new(stern + 5, 10), new(17, 10), new(26, 6));
        }

        private void LandmarkShape(Color fill, params ReadOnlySpan<Vector2> points)
        {
            Span<Vector2> screen = stackalloc Vector2[points.Length + 1];
            for (int i = 0; i < points.Length; i++)
            {
                screen[i] = center + points[i] * scale;
            }

            screen[^1] = screen[0];
            canvas.DrawColoredPolygon(screen[..^1], fill, ReadOnlySpan<Vector2>.Empty, null);
            canvas.DrawPolyline(screen, Ink, Math.Max(0.9f, (emphasized ? 1.9f : 1.55f) * scale), true);
        }

        private void LandmarkStroke(Color color, float width, params ReadOnlySpan<Vector2> points)
        {
            Span<Vector2> screen = stackalloc Vector2[points.Length];
            for (int i = 0; i < points.Length; i++)
            {
                screen[i] = center + points[i] * scale;
            }
            canvas.DrawPolyline(screen, color, Math.Max(0.72f, width * scale), true);
        }
    }
}
