using System.Numerics;
using Meitou.Data.Textures;
using Meitou.Data.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The pictures of the map title. The map is the player's own <c>GUI_Map.dds</c>, printed at run time in ink on pale paper with the towns' safe zones and
/// the roads (<see cref="HomeFile"/>): nothing of the game's is shipped. Places are in map pixels, those of the game's 8192 wide map.
/// </summary>
static class MapTitleArt
{
    #region Map

    /// <summary>
    /// The width and height of the game's map, and how many of its pixels one of the picture covers.
    /// </summary>
    internal const int MapPixels = 8192, PixelStep = 2;

    /// <summary>
    /// Map pixels a metre covers.
    /// </summary>
    internal const float PixelsPerMetre = 10 * MapPixels / 294912f;

    /// <summary>
    /// The part of the map a 1600x900 title shows: its corner and its width.
    /// </summary>
    internal const float FrameLeft = 40, FrameTop = 2540, FrameWidth = 4148;

    /// <summary>
    /// The width of the roads' dashes and the circles' rims, and the radius of a town's mark.
    /// </summary>
    internal const float RoadWidth = 7.8f, RimWidth = 3.9f, MarkRadius = 18;

    /// <summary>
    /// The lengths of a road's dash and of the gap after it.
    /// </summary>
    const float Dash = 28, DashGap = 21;

    /// <summary>
    /// Map pixels one unit of the 1600x900 frame covers.
    /// </summary>
    internal const float Zoom = FrameWidth / 1600;

    /// <summary>
    /// The middle of a road's first dash and the distance between two, in units of the frame.
    /// </summary>
    internal const float DashMiddle = Dash / 2 / Zoom, DashPitch = (Dash + DashGap) / Zoom;

    /// <summary>
    /// How far the relief and the shores are blurred.
    /// </summary>
    const float ReliefBlur = 45, ShoreBlur = 8.6f;

    /// <summary>
    /// The bare paper the menu is on, the map's paper, its ink, the ink of the roads and rims, the tint of a safe zone and a town's mark.
    /// </summary>
    internal static readonly Vector3 Bare = Rgb(216, 204, 176);

    /// <inheritdoc cref="Bare"/>
    static readonly Vector3 Paper = Rgb(214, 200, 168), Ink = Rgb(70, 34, 20), RoadInk = Rgb(122, 36, 19), SafeTint = Rgb(147, 50, 29),
        MarkInk = Rgb(27, 16, 12), SandShade = Rgb(138, 106, 72), SandLight = Rgb(230, 220, 194);

    /// <summary>
    /// The colour of the 0-255 channels.
    /// </summary>
    static Vector3 Rgb(int r, int g, int b) => new Vector3(r, g, b) / 255;

    /// <summary>
    /// The place of a world position on the map.
    /// </summary>
    internal static Vector2 OnMap(float x, float z) => Ui.WorldMap.MapPoint(new(x, 0, z)) * MapPixels;

    /// <summary>
    /// The place of a map pixel in the 1600x900 frame.
    /// </summary>
    internal static Vector2 OnFrame(Vector2 map) => (map - new Vector2(FrameLeft, FrameTop)) / Zoom;

    /// <summary>
    /// The printed map of <paramref name="area"/>, with the towns and roads of <paramref name="home"/>. Slow (a few tenths of a second): for a worker.
    /// </summary>
    internal static RgbaImage Print(string mapFile, UiRect area, HomeFile home)
    {
        var (red, green, blue) = Read(mapFile, area, out int width, out int height);
        var sea = new float[width * height];
        for (int i = 0; i < sea.Length; i++) sea[i] = Math.Clamp((blue[i] - red[i] + 0.05f) * 12, 0, 1);

        var raised = Relief(red, green, blue, width, height);
        sea = Blur(sea, width, height, ShoreBlur / PixelStep);

        var image = new RgbaImage(width, height);
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float warm = Math.Clamp((red[i] - blue[i]) * 1.5f, 0, 1);
                Put(image, i, Print(raised[i], warm, sea[i], Grain(area.X + x * PixelStep, area.Y + y * PixelStep)));
            }
        });

        DrawZones(image, area, home.Towns ?? []);
        DrawRoads(image, area, home.Roads ?? []);
        DrawMarks(image, area, home.Towns ?? []);
        Bleach(image, area);
        return image;
    }

    /// <summary>
    /// The relief of <paramref name="area"/> alone, faint as in sand: what the footprints of the loading screen cross. For a worker, as
    /// <see cref="Print(string, UiRect, HomeFile)"/>.
    /// </summary>
    internal static RgbaImage Sand(string mapFile, UiRect area)
    {
        var (red, green, blue) = Read(mapFile, area, out int width, out int height);
        var raised = Relief(red, green, blue, width, height);
        var image = new RgbaImage(width, height);
        Parallel.For(0, raised.Length, i =>
            Put(image, i, Vector3.Lerp(Bare, Vector3.Lerp(SandShade, SandLight, Ease(Math.Clamp((raised[i] - 0.1f) / 0.8f, 0, 1))), 0.42f)));
        return image;
    }

    /// <summary>
    /// How raised each point is against the land round it, 0..1, 0.5 for flat ground, by the map's lightness.
    /// </summary>
    static float[] Relief(float[] red, float[] green, float[] blue, int width, int height)
    {
        var grey = new float[width * height];
        for (int i = 0; i < grey.Length; i++) grey[i] = red[i] * 0.3f + green[i] * 0.59f + blue[i] * 0.11f;

        var soft = Blur(grey, width, height, ReliefBlur / PixelStep);
        for (int i = 0; i < grey.Length; i++) grey[i] = Math.Clamp(0.5f + (grey[i] - soft[i]) * 2.1f, 0, 1);
        return grey;
    }

    /// <summary>
    /// One point of the print: paper warmed by the land's colour, inked by its relief and darkened over the sea.
    /// </summary>
    static Vector3 Print(float relief, float warm, float sea, float grain)
    {
        float ink = Math.Clamp((0.60f - relief) * 1.25f, 0, 1) * (1 - sea);
        var land = Paper * grain * (Vector3.One - warm * (1 - sea) * new Vector3(0.05f, 0.17f, 0.30f));
        return Vector3.Lerp(land, Ink, ink) * (Vector3.One - sea * new Vector3(0.26f, 0.17f, 0.12f));
    }

    /// <summary>
    /// The channels (0..1) of the map over <paramref name="area"/>, a value every <see cref="PixelStep"/> map pixels; its edge goes on outside it.
    /// </summary>
    static (float[] Red, float[] Green, float[] Blue) Read(string file, UiRect area, out int width, out int height)
    {
        var dds = DdsReader.ReadFile(file);
        int level = 0;
        while (level + 1 < dds.MipCount && Math.Max(1, dds.Width >> (level + 1)) >= MapPixels / PixelStep) level++;

        var map = DdsDecoder.Decode(dds, 0, level);
        int w = width = (int)(area.Width / PixelStep), h = height = (int)(area.Height / PixelStep);
        float across = map.Width / (float)MapPixels, down = map.Height / (float)MapPixels;
        float[] red = new float[w * h], green = new float[w * h], blue = new float[w * h];
        Parallel.For(0, h, y =>
        {
            int row = Math.Clamp((int)((area.Y + y * PixelStep) * down), 0, map.Height - 1) * map.Width;
            for (int x = 0; x < w; x++)
            {
                int from = (row + Math.Clamp((int)((area.X + x * PixelStep) * across), 0, map.Width - 1)) * 4, to = y * w + x;
                red[to] = map.Pixels[from] / 255f;
                green[to] = map.Pixels[from + 1] / 255f;
                blue[to] = map.Pixels[from + 2] / 255f;
            }
        });
        return (red, green, blue);
    }

    /// <summary>
    /// The paper's brightness at a map pixel: broad stains and a fine grain.
    /// </summary>
    static float Grain(float x, float y) => 0.93f + Noise(x / 415, y / 415) * 0.10f + Noise(x / 3.5f, y / 3.5f) * 0.035f;

    /// <summary>
    /// Smooth noise, 0..1, a new value every whole step.
    /// </summary>
    internal static float Noise(float x, float y)
    {
        int column = (int)MathF.Floor(x), row = (int)MathF.Floor(y);
        float u = Ease(x - column), v = Ease(y - row);
        float top = float.Lerp(Random(column, row), Random(column + 1, row), u);
        float bottom = float.Lerp(Random(column, row + 1), Random(column + 1, row + 1), u);
        return float.Lerp(top, bottom, v);
    }

    /// <summary>
    /// The same value, 0..1, for the same step of <see cref="Noise"/>.
    /// </summary>
    static float Random(int column, int row)
    {
        uint hash = (uint)column * 374761393u + (uint)row * 668265263u;
        hash = (hash ^ (hash >> 13)) * 1274126177u;
        return ((hash ^ (hash >> 16)) & 0xffff) / 65535f;
    }

    /// <summary>
    /// Smoothstep of <paramref name="t"/>.
    /// </summary>
    static float Ease(float t) => t * t * (3 - 2 * t);

    #endregion

    #region Towns and roads

    /// <summary>
    /// Each town's safe zone and its rim.
    /// </summary>
    static void DrawZones(RgbaImage image, UiRect area, HomeTown[] towns)
    {
        foreach (var town in towns)
        {
            var at = OnMap(town.X, town.Z);
            float radius = town.SafeMeters * PixelsPerMetre;
            Paint(image, area, at, at, radius + RimWidth, distance =>
            {
                float rim = Cover(MathF.Abs(distance - radius) - RimWidth / 2);
                return (Vector3.Lerp(SafeTint, RoadInk, rim), MathF.Max(Cover(distance - radius) * 0.12f, rim));
            });
        }
    }

    /// <summary>
    /// The towns' marks, over the roads.
    /// </summary>
    static void DrawMarks(RgbaImage image, UiRect area, HomeTown[] towns)
    {
        foreach (var at in towns.Select(town => OnMap(town.X, town.Z)))
            Paint(image, area, at, at, MarkRadius + PixelStep, distance => (MarkInk, Cover(distance - MarkRadius)));
    }

    /// <summary>
    /// The roads as dashed lines.
    /// </summary>
    static void DrawRoads(RgbaImage image, UiRect area, float[][][] roads)
    {
        foreach (var road in roads)
        {
            var points = RoadLine(road);
            float along = 0;
            for (int i = 1; i < points.Count; i++)
            {
                if (along % (Dash + DashGap) < Dash)
                    Paint(image, area, points[i - 1], points[i], RoadWidth, distance => (RoadInk, Cover(distance - RoadWidth / 2)));

                along += Vector2.Distance(points[i - 1], points[i]);
            }
        }
    }

    /// <summary>
    /// The line of a road of <see cref="HomeFile.Roads"/> on the map.
    /// </summary>
    internal static List<Vector2> RoadLine(float[][] road) => Curve([.. road.Where(p => p.Length >= 2).Select(p => OnMap(p[0], p[1]))]);

    /// <summary>
    /// A smooth line through <paramref name="points"/> (Catmull-Rom), in steps short enough for the dashes.
    /// </summary>
    static List<Vector2> Curve(Vector2[] points)
    {
        const float step = 7;
        var line = new List<Vector2>();
        for (int i = 0; i + 1 < points.Length; i++)
        {
            Vector2 from = points[i], to = points[i + 1], before = points[Math.Max(0, i - 1)], after = points[Math.Min(points.Length - 1, i + 2)];
            int steps = Math.Max(1, (int)(Vector2.Distance(from, to) / step));
            for (int k = 0; k < steps; k++) line.Add(Between(before, from, to, after, k / (float)steps));
        }

        if (points.Length > 0) line.Add(points[^1]);
        return line;
    }

    /// <summary>
    /// The point at <paramref name="t"/> from <paramref name="from"/> to <paramref name="to"/> on the curve that also passes the two points round them.
    /// </summary>
    static Vector2 Between(Vector2 before, Vector2 from, Vector2 to, Vector2 after, float t) =>
        (2 * from + (to - before) * t + (2 * before - 5 * from + 4 * to - after) * (t * t) + (3 * from - before - 3 * to + after) * (t * t * t)) / 2;

    /// <summary>
    /// Blends what <paramref name="ink"/> gives for each point's distance to the line from <paramref name="a"/> to <paramref name="b"/>, as far as
    /// <paramref name="reach"/> from it. Distances are in map pixels.
    /// </summary>
    static void Paint(RgbaImage image, UiRect area, Vector2 a, Vector2 b, float reach, Func<float, (Vector3 Colour, float Alpha)> ink)
    {
        Vector2 low = Vector2.Min(a, b) - new Vector2(reach), high = Vector2.Max(a, b) + new Vector2(reach);
        int left = Math.Max(0, (int)((low.X - area.X) / PixelStep)), right = Math.Min(image.Width - 1, (int)((high.X - area.X) / PixelStep) + 1);
        int top = Math.Max(0, (int)((low.Y - area.Y) / PixelStep)), bottom = Math.Min(image.Height - 1, (int)((high.Y - area.Y) / PixelStep) + 1);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                var (colour, alpha) = ink(Distance(new(area.X + x * PixelStep, area.Y + y * PixelStep), a, b));
                if (alpha <= 0) continue;

                int at = y * image.Width + x;
                Put(image, at, Vector3.Lerp(Get(image, at), colour, alpha));
            }
    }

    /// <summary>
    /// How far <paramref name="p"/> is from the line between <paramref name="a"/> and <paramref name="b"/>.
    /// </summary>
    static float Distance(Vector2 p, Vector2 a, Vector2 b)
    {
        var line = b - a;
        float length = line.LengthSquared();
        float t = length > 0 ? Math.Clamp(Vector2.Dot(p - a, line) / length, 0, 1) : 0;
        return Vector2.Distance(p, a + line * t);
    }

    /// <summary>
    /// How much of a picture's pixel is inside an edge <paramref name="outside"/> map pixels away.
    /// </summary>
    static float Cover(float outside) => Math.Clamp(0.5f - outside / PixelStep, 0, 1);

    /// <summary>
    /// Leaves the paper bare on the left, where the menu is: all of it at the edge, none past 38 hundredths of the frame.
    /// </summary>
    static void Bleach(RgbaImage image, UiRect area) => Parallel.For(0, image.Height, y =>
    {
        for (int x = 0; x < image.Width; x++)
        {
            float left = area.X + x * PixelStep, bare = Bareness((left - FrameLeft) / FrameWidth);
            if (bare <= 0) return;

            int i = y * image.Width + x;
            Put(image, i, Vector3.Lerp(Get(image, i), Bare * Grain(left, area.Y + y * PixelStep), bare));
        }
    });

    /// <summary>
    /// How bare the paper is at a part of the frame's width.
    /// </summary>
    static float Bareness(float at) => at < 0.06f ? 1
        : at < 0.20f ? float.Lerp(1, 0.816f, (at - 0.06f) / 0.14f)
        : Math.Clamp(float.Lerp(0.816f, 0, (at - 0.20f) / 0.18f), 0, 1);

    #endregion

    #region Small pictures

    /// <summary>
    /// The bare paper at the left of the frame as a strip one frame wide, to lay over a picture that has none.
    /// </summary>
    internal static RgbaImage Veil()
    {
        const int width = 400;
        var image = new RgbaImage(width, 1);
        for (int x = 0; x < width; x++) Put(image, x, Bare, Bareness(x / (float)width));
        return image;
    }

    /// <summary>
    /// The print of a right foot that points to the right, white: the sole and the heel, over <see cref="FootLength"/> by <see cref="FootWidth"/> units.
    /// </summary>
    internal static RgbaImage Foot()
    {
        const int scale = 10;
        var image = new RgbaImage(FootLength * scale, FootWidth * scale);
        for (int i = 0; i < image.Width * image.Height; i++)
        {
            var at = new Vector2(i % image.Width + 0.5f, i / image.Width + 0.5f) / scale - new Vector2(FootLength, FootWidth) / 2;
            float sole = Oval(at, new(1.9f + at.Y * 0.18f, 0.1f), new(3.7f, 2.1f - at.X * 0.03f)), heel = Oval(at, new(-3.8f, -0.25f), new(1.9f, 1.6f));
            Put(image, i, Vector3.One, Math.Max(sole, heel));
        }

        return image;
    }

    /// <summary>
    /// The size of <see cref="Foot"/>, in units of the frame, with a clear edge so that it stays smooth when turned.
    /// </summary>
    internal const int FootLength = 14, FootWidth = 6;

    /// <summary>
    /// How much of a point an oval round <paramref name="middle"/> covers, with a soft edge.
    /// </summary>
    static float Oval(Vector2 at, Vector2 middle, Vector2 radius) => Math.Clamp((1 - ((at - middle) / radius).Length()) * 5, 0, 1);

    /// <summary>
    /// A label's paper, its stained edge and its ink, and the red of a seal's ring.
    /// </summary>
    static readonly Vector3 LabelPaper = Rgb(228, 215, 184), LabelStain = Rgb(184, 158, 114), LabelInk = Rgb(44, 24, 16), SealInk = Rgb(163, 58, 32);

    /// <summary>
    /// The darker edge of the whole screen.
    /// </summary>
    internal static RgbaImage Vignette(Vector3 colour)
    {
        const int width = 160, height = 90;
        var image = new RgbaImage(width, height);
        for (int i = 0; i < width * height; i++)
        {
            float across = (i % width / (width - 1f) - 0.62f) / 0.877f, down = (i / width / (height - 1f) - 0.55f) / 0.778f;
            float outwards = MathF.Sqrt(across * across + down * down);
            Put(image, i, colour, Math.Clamp((outwards - 0.55f) / 0.45f, 0, 1) * 0.30f);
        }

        return image;
    }

    /// <summary>
    /// The shadow of a <paramref name="width"/> by <paramref name="height"/> plate, blurred by <paramref name="blur"/>, with twice that around it.
    /// </summary>
    internal static RgbaImage Shadow(int width, int height, int blur, Vector3 colour)
    {
        int w = width + 4 * blur, h = height + 4 * blur;
        var plate = new float[w * h];
        for (int y = 2 * blur; y < h - 2 * blur; y++) plate.AsSpan(y * w + 2 * blur, width).Fill(1);

        plate = Blur(plate, w, h, blur / 2f);
        var image = new RgbaImage(w, h);
        for (int i = 0; i < plate.Length; i++) Put(image, i, colour, plate[i]);
        return image;
    }

    /// <summary>
    /// A white ring of <paramref name="radius"/> to the middle of its line, <paramref name="line"/> wide, in a square of <paramref name="size"/>.
    /// </summary>
    internal static RgbaImage Ring(int size, float radius, float line)
    {
        var image = new RgbaImage(size, size);
        for (int i = 0; i < size * size; i++)
        {
            float distance = Vector2.Distance(new(i % size + 0.5f, i / size + 0.5f), new(size / 2f));
            Put(image, i, Vector3.One, Math.Clamp(line / 2 + 0.5f - MathF.Abs(distance - radius), 0, 1));
        }

        return image;
    }

    /// <summary>
    /// A white line lying flat with a clear row above and below, so it stays smooth when turned.
    /// </summary>
    internal static RgbaImage Line()
    {
        var image = new RgbaImage(4, 5);
        for (int i = 0; i < 20; i++) Put(image, i, Vector3.One, i is >= 4 and < 16 ? 1 : 0);
        return image;
    }

    /// <summary>
    /// The frame of a label printed on the map: worn paper the relief shows through, in a double line of uneven ink with hollow corners.
    /// <paramref name="s"/> is the title's scale.
    /// </summary>
    internal static RgbaImage Cartouche(int width, int height, float s)
    {
        var image = new RgbaImage(width, height);
        Parallel.For(0, height, y =>
        {
            for (int x = 0; x < width; x++)
            {
                float inside = InCartouche(x + 0.5f, y + 0.5f, width, height, s) + (Noise(x / (7 * s), y / (7 * s)) - 0.5f) * 2 * s;
                float wear = Wear(x, y, s);
                float outer = Stroke(inside - 3 * s, (1.4f + wear) * s) * (0.65f + 0.35f * wear);
                float inner = Stroke(inside - 8 * s, 1.1f * s) * (0.35f + 0.5f * wear);
                float ink = Math.Max(outer, inner), stain = MathF.Exp(-MathF.Max(inside, 0) / (13 * s));
                float paper = Math.Clamp(inside - 2 * s, 0, 1) * (0.62f + 0.2f * stain);
                var sheet = Vector3.Lerp(LabelPaper, LabelStain, stain * 0.8f) * Grain(x * 3 / s, y * 3 / s);
                float alpha = ink + paper * (1 - ink);
                Put(image, y * width + x, alpha > 0 ? (LabelInk * ink + sheet * (paper * (1 - ink))) / alpha : LabelInk, alpha);
            }
        });
        return image;
    }

    /// <summary>
    /// How far inside the frame's outline a point is: the nearest side, or the arc that hollows the nearest corner.
    /// </summary>
    static float InCartouche(float x, float y, int width, int height, float s)
    {
        float right = MathF.Min(x, width - x), down = MathF.Min(y, height - y);
        return MathF.Min(MathF.Min(right, down), new Vector2(right, down).Length() - 9 * s);
    }

    /// <summary>
    /// <paramref name="avatar"/> as a print on the map: in the map's inks, round, in a brushed red ring like the wordmark's; the ring alone for null.
    /// </summary>
    internal static RgbaImage Seal(RgbaImage? avatar, int size, float s)
    {
        float middle = size / 2f, radius = middle - 4 * s;
        int across = (int)MathF.Ceiling(2 * radius), corner = (size - across) / 2;
        var face = avatar is null ? null : Shrink(avatar, across, across);
        var image = new RgbaImage(size, size);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var from = new Vector2(x + 0.5f - middle, y + 0.5f - middle);
                float wear = Wear(x, y, s), turn = MathF.Atan2(from.Y, from.X) / MathF.Tau + 0.5f;
                float outside = from.Length() - radius + (Noise(turn * 9, 3) - Noise(0, 3)) * MathF.Min(turn, 1 - turn) * 3 * s;
                float ring = Stroke(outside, (2.6f + 2.2f * MathF.Sin(turn * MathF.PI)) * s) * (0.75f + 0.25f * wear);
                float print = face is null ? 0 : Math.Clamp(0.5f - outside, 0, 1) * 0.94f;
                var tone = face is null ? RoadInk : Sepia(Sample(face, x - corner, y - corner)) * (0.94f + 0.08f * wear);
                float alpha = ring + print * (1 - ring);
                Put(image, y * size + x, alpha > 0 ? (SealInk * ring + tone * (print * (1 - ring))) / alpha : SealInk, alpha);
            }

        return image;
    }

    /// <summary>
    /// The pixel of <paramref name="image"/> at a place, or its nearest edge's.
    /// </summary>
    static Vector3 Sample(RgbaImage image, int x, int y) =>
        Get(image, Math.Clamp(y * image.Height / image.Width, 0, image.Height - 1) * image.Width + Math.Clamp(x, 0, image.Width - 1));

    /// <summary>
    /// <paramref name="colour"/> in the map's brown ink on its paper, by its lightness.
    /// </summary>
    static Vector3 Sepia(Vector3 colour) =>
        Vector3.Lerp(LabelInk, LabelPaper, Ease(Math.Clamp(Vector3.Dot(colour, new(0.3f, 0.59f, 0.11f)) * 1.1f, 0, 1)));

    /// <summary>
    /// How much ink the paper took at a place, 0..1.
    /// </summary>
    static float Wear(float x, float y, float s) =>
        Math.Clamp((Noise(x / (6 * s), y / (6 * s)) * 0.6f + Noise(x / (1.6f * s), y / (1.6f * s)) * 0.4f - 0.2f) * 1.6f, 0, 1);

    /// <summary>
    /// How much of a pixel a line <paramref name="line"/> wide covers, <paramref name="away"/> from its middle.
    /// </summary>
    static float Stroke(float away, float line) => Math.Clamp(line / 2 + 0.5f - MathF.Abs(away), 0, 1);

    /// <summary>
    /// <paramref name="image"/> (straight alpha) made smaller, each point the mean of what it covers.
    /// </summary>
    internal static RgbaImage Shrink(RgbaImage image, int width, int height)
    {
        if (width >= image.Width || height >= image.Height) return image;

        var small = new RgbaImage(width, height);
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                var sum = Vector3.Zero;
                float alpha = 0;
                int left = x * image.Width / width, right = Math.Max(left + 1, (x + 1) * image.Width / width);
                int top = y * image.Height / height, bottom = Math.Max(top + 1, (y + 1) * image.Height / height);
                for (int v = top; v < bottom; v++)
                    for (int u = left; u < right; u++)
                    {
                        int at = v * image.Width + u;
                        float opaque = image.Pixels[at * 4 + 3] / 255f;
                        sum += Get(image, at) * opaque;
                        alpha += opaque;
                    }

                Put(small, y * width + x, alpha > 0 ? sum / alpha : Vector3.Zero, alpha / ((right - left) * (bottom - top)));
            }

        return small;
    }

    #endregion

    #region Pixels

    /// <summary>
    /// The colour of pixel <paramref name="at"/>, 0..1.
    /// </summary>
    static Vector3 Get(RgbaImage image, int at) =>
        new Vector3(image.Pixels[at * 4], image.Pixels[at * 4 + 1], image.Pixels[at * 4 + 2]) / 255;

    /// <summary>
    /// Writes pixel <paramref name="at"/> from 0..1 channels.
    /// </summary>
    static void Put(RgbaImage image, int at, Vector3 colour, float alpha = 1)
    {
        var c = Vector4.Clamp(new(colour, alpha), Vector4.Zero, Vector4.One) * 255 + new Vector4(0.5f);
        image.Pixels[at * 4] = (byte)c.X;
        image.Pixels[at * 4 + 1] = (byte)c.Y;
        image.Pixels[at * 4 + 2] = (byte)c.Z;
        image.Pixels[at * 4 + 3] = (byte)c.W;
    }

    /// <summary>
    /// <paramref name="values"/> blurred by about <paramref name="sigma"/>: three box blurs each way, the edges held.
    /// </summary>
    static float[] Blur(float[] values, int width, int height, float sigma)
    {
        int radius = Math.Max(1, (int)MathF.Round((MathF.Sqrt(4 * sigma * sigma + 1) - 1) / 2));
        for (int pass = 0; pass < 3; pass++) values = BlurAndTurn(BlurAndTurn(values, width, height, radius), height, width, radius);
        return values;
    }

    /// <summary>
    /// The means of <paramref name="radius"/> values each side along the rows, with rows and columns swapped.
    /// </summary>
    static float[] BlurAndTurn(float[] values, int width, int height, int radius)
    {
        var turned = new float[values.Length];
        Parallel.For(0, height, y =>
        {
            var row = values.AsSpan(y * width, width);
            float sum = 0;
            for (int k = -radius; k <= radius; k++) sum += row[Math.Clamp(k, 0, width - 1)];

            for (int x = 0; x < width; x++)
            {
                turned[x * height + y] = sum / (2 * radius + 1);
                sum += row[Math.Min(width - 1, x + radius + 1)] - row[Math.Max(0, x - radius)];
            }
        });
        return turned;
    }

    #endregion
}
