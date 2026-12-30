using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Sky;
using Meitou.Game.Rendering.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// Paints the loading screen's sheet of paper over the whole window, with a <see cref="Sketch"/> drawn as far as the load is and the plain foot the
/// texts go on. A small program of its own, so the interface's stays as it is.
/// </summary>
sealed class SketchPass : IDisposable
{
    #region Shader

    /// <summary>
    /// One triangle over the window; <c>vAt</c> is the place in pixels from its top left corner.
    /// </summary>
    const string Vertex = """
        #version 330 core
        uniform vec2 uWindow;
        out vec2 vAt;
        void main()
        {
            vec2 corner = vec2((gl_VertexID << 1) & 2, gl_VertexID & 2);
            vAt = corner * uWindow;
            gl_Position = vec4(corner.x * 2.0 - 1.0, 1.0 - corner.y * 2.0, 0.0, 1.0);
        }
        """;

    /// <summary>
    /// The paper's grain, the strokes whose time has come, each a moment darker while its ink is wet, and the foot. In a window of another shape the
    /// drawing fades out at the edges that fall inside it.
    /// </summary>
    const string Fragment = """
        #version 330 core
        in vec2 vAt;
        uniform vec2 uWindow;
        uniform vec4 uPlace;
        uniform float uUnit;
        uniform float uDone;
        uniform float uOpacity;
        uniform float uDrawn;
        uniform sampler2D uLayers;
        uniform sampler2D uTimes;
        out vec4 fragColour;

        float chance(ivec2 p)
        {
            uint h = uint(p.x) * 374761393u + uint(p.y) * 668265263u;
            h = (h ^ (h >> 13u)) * 1274126177u;
            return float((h ^ (h >> 16u)) & 65535u) / 65535.0;
        }

        float noise(vec2 at)
        {
            ivec2 p = ivec2(floor(at));
            vec2 t = fract(at);
            t = t * t * (3.0 - 2.0 * t);
            float top = mix(chance(p), chance(p + ivec2(1, 0)), t.x);
            float bottom = mix(chance(p + ivec2(0, 1)), chance(p + ivec2(1, 1)), t.x);
            return mix(top, bottom, t.y);
        }

        vec3 draw(vec3 paper, vec2 uv)
        {
            vec3 layer = textureLod(uLayers, uv, 0.0).rgb;
            vec3 time = textureLod(uTimes, uv, 0.0).rgb;
            float now = uDone * 1.02;
            vec3 passed = clamp((vec3(now) - time) / 0.010, 0.0, 1.0);
            vec3 colour = mix(paper, vec3(0.361, 0.259, 0.188), min(1.0, layer.r * 0.80 * passed.r));
            float ink = layer.g * (0.62 * passed.g + 0.38 * passed.b);
            float wet = passed.g * exp(-max(0.0, now - time.g) * 26.0) * (1.0 - smoothstep(0.96, 1.0, uDone));
            return mix(colour, mix(vec3(0.188, 0.098, 0.063), vec3(0.075, 0.030, 0.020), wet), min(1.0, ink * (1.0 + 0.35 * wet)));
        }

        float shown(vec2 uv)
        {
            vec2 reach = clamp(uPlace.xy / uPlace.zw, vec2(0.02), vec2(0.10, 0.14));
            float sides = uPlace.x > 0.0 ? smoothstep(0.0, reach.x, min(uv.x, 1.0 - uv.x)) : 1.0;
            return uPlace.y > 0.0 ? sides * smoothstep(0.0, reach.y, uv.y) : sides;
        }

        void main()
        {
            vec2 at = vAt / uUnit;
            float grain = 0.93 + noise(at / 260.0) * 0.09 + noise(at / 40.0) * 0.02 + noise(at / 2.0) * 0.04;
            vec3 colour = vec3(0.871, 0.820, 0.698) * grain;

            vec2 uv = (vAt - uPlace.xy) / uPlace.zw;
            bool inside = uv.x > 0.0 && uv.y > 0.0 && uv.x < 1.0 && uv.y < 1.0;
            if (uDrawn > 0.5 && inside) colour = mix(colour, draw(colour, uv), shown(uv));

            float down = 1.0 - (uWindow.y - vAt.y) / (330.0 * uUnit);
            float foot = down < 0.48 ? max(down, 0.0) / 0.48 * 0.90 : min(0.90 + (down - 0.48) / 0.18 * 0.10, 1.0);
            fragColour = vec4(mix(colour, vec3(0.863, 0.808, 0.686), foot), uOpacity);
        }
        """;

    #endregion

    #region Drawing

    /// <summary>
    /// The GPU context (Vulkan or Metal).
    /// </summary>
    readonly IGpuContext _gpu;

    /// <summary>
    /// The compiled program.
    /// </summary>
    readonly LegacyProgram _program;

    /// <summary>
    /// The program's pipelines.
    /// </summary>
    readonly NativeSegment _segment;

    /// <summary>
    /// The window's size, the drawing's place in it, the pixels of one unit of the 1600x900 frame, how much of the drawing is done, how much of the
    /// sheet shows, and whether there is a drawing.
    /// </summary>
    readonly UniformHandle _window, _place, _unit, _done, _opacity, _drawn;

    /// <summary>
    /// The drawing's pictures.
    /// </summary>
    readonly SamplerSlot _layers, _times;

    /// <summary>
    /// The drawing on the GPU; null without one.
    /// </summary>
    (GpuTexture LayersTexture, SampledTexture Layers, GpuTexture TimesTexture, SampledTexture Times)? _sketch;

    /// <summary>
    /// Compiles the program.
    /// </summary>
    internal SketchPass(IGpuContext gpu)
    {
        _gpu = gpu;
        _program = LegacyProgram.Create(gpu, Vertex, Fragment, "kenshimo sheet");
        _segment = new(gpu, _program, PrimitiveType.Triangles, "kenshimo sheet");
        (_window, _place, _unit) = (_program.Uniform("uWindow"), _program.Uniform("uPlace"), _program.Uniform("uUnit"));
        (_done, _opacity, _drawn) = (_program.Uniform("uDone"), _program.Uniform("uOpacity"), _program.Uniform("uDrawn"));
        (_layers, _times) = (_program.Sampler("uLayers"), _program.Sampler("uTimes"));
    }

    /// <summary>
    /// Whether there is a drawing to paint.
    /// </summary>
    internal bool HasSketch => _sketch is not null;

    /// <summary>
    /// Puts <paramref name="sketch"/> on the GPU in place of the one before; null leaves the paper bare.
    /// </summary>
    internal void SetSketch(Sketch? sketch, MeitouUiRenderer renderer)
    {
        _sketch?.LayersTexture.Dispose();
        _sketch?.TimesTexture.Dispose();
        _sketch = null;
        if (sketch is null) return;

        var (layersTexture, layers) = renderer.CreateRgbaTexture(sketch.Layers, "kenshimo sketch layers");
        var (timesTexture, times) = renderer.CreateRgbaTexture(sketch.Times, "kenshimo sketch times");
        _sketch = (layersTexture, layers, timesTexture, times);
    }

    /// <summary>
    /// Paints the sheet on all of <paramref name="target"/>: the drawing in <paramref name="place"/> as far as <paramref name="done"/> (0..1), everything
    /// at <paramref name="opacity"/>; <paramref name="unit"/> is how many pixels one unit of the 1600x900 frame takes.
    /// </summary>
    internal void Draw(GpuTexture target, int width, int height, UiRect place, float unit, float done, float opacity)
    {
        _program.Set(_window, width, height);
        _program.Set(_place, place.X, place.Y, place.Width, place.Height);
        _program.Set(_unit, unit);
        _program.Set(_done, done);
        _program.Set(_opacity, opacity);
        _program.Set(_drawn, HasSketch ? 1f : 0f);
        _program.Bind(_layers, _sketch?.Layers ?? default);
        _program.Bind(_times, _sketch?.Times ?? default);

        var window = PassTargets.Of(target, null).At(new PixelViewport(0, 0, width, height, 0, 1)) with { Scissor = new PixelRect(0, 0, (uint)width, (uint)height) };
        var state = DrawState.For(window.Formats, _gpu.DepthClamp,
            blend: new BlendState(true, BlendingFactor.SrcAlpha, BlendingFactor.OneMinusSrcAlpha,
                AlphaSrc: BlendingFactor.One, AlphaDst: BlendingFactor.OneMinusSrcAlpha));
        var cmd = _gpu.BeginNative("kenshimo sheet");
        cmd.BeginRendering(window.Rendering);
        state.Record(cmd, window);
        cmd.BindPipeline(_segment.Get(state, window.Formats, null));
        _program.Flush(cmd);
        cmd.Draw(3);
        cmd.EndRendering();
        _gpu.EndNative(cmd);
    }

    /// <summary>
    /// Releases the program and the drawing.
    /// </summary>
    public void Dispose()
    {
        _sketch?.LayersTexture.Dispose();
        _sketch?.TimesTexture.Dispose();
        _sketch = null;
        _program.Dispose();
    }

    #endregion
}
