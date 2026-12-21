using System.Numerics;
using Raylib_cs;
using static Raylib_cs.Raylib;

/// <summary>
/// The camera's finishing pass: darkness with moving lights, bloom, heat haze over the lava and a vignette.
/// Lights and bloom run at a quarter of the resolution, so the cost stays small.
/// </summary>
sealed class Lens : IDisposable
{
    const string Common = """
        #define PI 3.14159265
        float hash(vec2 p) { p = fract(p * vec2(123.34, 345.45)); p += dot(p, p + 34.345); return fract(p.x * p.y); }
        float noise(vec2 p)
        {
            vec2 i = floor(p), f = fract(p);
            f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y);
        }
        """;
#if BROWSER
    const string Head = "#version 100\n#ifdef GL_FRAGMENT_PRECISION_HIGH\nprecision highp float;\n#else\nprecision mediump float;\n#endif\nvarying vec2 fragTexCoord;\nvarying vec4 fragColor;\n#define OUT gl_FragColor\n#define TEX texture2D\n";
#else
    const string Head = "#version 330\nin vec2 fragTexCoord;\nin vec4 fragColor;\nout vec4 result;\n#define OUT result\n#define TEX texture\n";
#endif
    const string Bright = """
        uniform sampler2D texture0;
        uniform sampler2D lights;
        void main()
        {
            vec3 c = TEX(texture0, fragTexCoord).rgb * TEX(lights, fragTexCoord).rgb * 1.5;
            float peak = max(c.r, max(c.g, c.b));
            OUT = vec4(c * smoothstep(0.78, 1.3, peak), 1.0);
        }
        """;
    const string Blur = """
        uniform sampler2D texture0;
        uniform vec2 stride;
        void main()
        {
            vec3 c = TEX(texture0, fragTexCoord).rgb * 0.227;
            c += (TEX(texture0, fragTexCoord + stride * 1.385).rgb + TEX(texture0, fragTexCoord - stride * 1.385).rgb) * 0.316;
            c += (TEX(texture0, fragTexCoord + stride * 3.231).rgb + TEX(texture0, fragTexCoord - stride * 3.231).rgb) * 0.0703;
            OUT = vec4(c, 1.0);
        }
        """;
    const string Final = """
        uniform sampler2D texture0;
        uniform sampler2D lights;
        uniform sampler2D bloom;
        uniform float time;
        uniform float lava;
        uniform float hurt;
        uniform float frost;
        uniform float aspect;
        uniform float dim;
        void main()
        {
            vec2 uv = fragTexCoord;
            float height = uv.y - lava;
            float haze = exp(-max(height, 0.0) * 9.0) * step(0.0, height + 0.02) * (1.0 - frost);
            uv.x += (noise(vec2(uv.y * 34.0 - time * 3.4, uv.x * 9.0)) - 0.5) * 0.007 * haze;
            vec2 away = (uv - 0.5) * vec2(aspect, 1.0);
            float far = dot(away, away);
            vec3 c;
            if (hurt > 0.01)
            {
                vec2 split = (uv - 0.5) * hurt * 0.022;
                c = vec3(TEX(texture0, uv + split).r, TEX(texture0, uv).g, TEX(texture0, uv - split).b);
            }
            else c = TEX(texture0, uv).rgb;
            c *= TEX(lights, uv).rgb * 1.5;
            c += TEX(bloom, uv).rgb * 0.62;
            c = mix(c, vec3(dot(c, vec3(0.3, 0.55, 0.15))) * vec3(0.72, 0.95, 1.22), frost * 0.22);
            c += frost * smoothstep(0.12, 0.42, far) * vec3(0.10, 0.22, 0.34);
            c += hurt * smoothstep(0.02, 0.4, far) * vec3(0.55, 0.03, 0.05);
            c *= 1.0 - smoothstep(0.10, 0.62, (uv.y - 0.5) * (uv.y - 0.5) * 1.5) * 0.8;
            c = c / (1.0 + max(max(c.r, max(c.g, c.b)) - 1.0, 0.0) * 0.6);
            OUT = vec4(c * dim, 1.0);
        }
        """;
    const string Molten = """
        uniform vec2 size;
        uniform vec2 origin;
        uniform float time;
        uniform float frost;
        float cells(vec2 p) { return noise(p) * 0.6 + noise(p * 2.3 + 7.0) * 0.3 + noise(p * 5.1 + 3.0) * 0.1; }
        void main()
        {
            vec2 p = fragTexCoord * size + origin;
            float wave = sin(p.x * 0.055 + time * 2.1) * 2.6 + sin(p.x * 0.13 - time * 3.3) * 1.5 + noise(vec2(p.x * 0.09, time * 1.3)) * 4.0;
            float d = fragTexCoord.y * size.y - 14.0 - wave;
            if (d < -1.2) discard;
            vec2 flow = vec2(p.x * 0.028 + sin(time * 0.3 + p.y * 0.01) * 0.6, d * 0.032 - time * 0.16);
            float n = cells(flow + cells(flow * 1.7 + time * 0.07) * 0.9);
            float vein = 1.0 - smoothstep(0.0, 0.17, abs(n - 0.5));
            vec3 deep = mix(vec3(0.62, 0.05, 0.03), vec3(0.93, 0.22, 0.04), exp(-d * 0.013));
            vec3 hot = mix(deep, vec3(1.0, 0.66, 0.14), vein * (0.45 + 0.55 * exp(-d * 0.022)));
            hot = mix(hot, vec3(0.32, 0.03, 0.06), smoothstep(0.62, 0.8, n) * 0.75);
            hot += vec3(1.0, 0.55, 0.12) * exp(-d * 0.11) * 0.7;
            hot = mix(hot, vec3(1.0, 0.97, 0.72), 1.0 - smoothstep(1.5, 4.5, d));
            vec3 ice = mix(vec3(0.10, 0.30, 0.52), vec3(0.62, 0.90, 1.0), vein * 0.6 + exp(-d * 0.05) * 0.5);
            ice = mix(ice, vec3(1.0), 1.0 - smoothstep(1.5, 5.0, d));
            OUT = vec4(mix(hot, ice, frost), smoothstep(-1.2, 0.2, d)) * fragColor;
        }
        """;

    sealed class Program(string source)
    {
        public readonly Shader Shader = LoadShaderFromMemory(null!, Head + Common + "\n" + source);
        readonly Dictionary<string, int> places = [];
        int Place(string name)
        {
            if (!places.TryGetValue(name, out int at)) places[name] = at = GetShaderLocation(Shader, name);
            return at;
        }
        public void Set(string name, float v) => SetShaderValue(Shader, Place(name), v, ShaderUniformDataType.Float);
        public void Set(string name, Vector2 v) => SetShaderValue(Shader, Place(name), v, ShaderUniformDataType.Vec2);
        public void Set(string name, Texture2D v) => SetShaderValueTexture(Shader, Place(name), v);
    }

    readonly Program bright = new(Bright), blur = new(Blur), final = new(Final), molten = new(Molten);
    RenderTexture2D scene, lights, glowA, glowB;
    int width, height;
    public float Hurt, Frost, Dim = 1;

    public void Fit(int w, int h)
    {
        if (w == width && h == height) return;
        Release();
        (width, height) = (w, h);
        scene = Target(w, h);
        int qw = Math.Max(8, w / 4), qh = Math.Max(8, h / 4);
        lights = Target(qw, qh);
        glowA = Target(qw, qh);
        glowB = Target(qw, qh);
    }

    static RenderTexture2D Target(int w, int h)
    {
        var t = LoadRenderTexture(w, h);
        SetTextureFilter(t.Texture, TextureFilter.Bilinear);
        SetTextureWrap(t.Texture, TextureWrap.Clamp);
        return t;
    }

    public void BeginScene() { BeginTextureMode(scene); ClearBackground(Color.Black); }
    public void BeginLights(Color ambient)
    {
        EndTextureMode();
        BeginTextureMode(lights);
        ClearBackground(ambient);
        BeginBlendMode(BlendMode.Additive);
    }
    public void EndLights() { EndBlendMode(); EndTextureMode(); }

    static void Copy(Texture2D from, int w, int h) =>
        DrawTexturePro(from, new(0, 0, from.Width, -from.Height), new(0, 0, w, h), Vector2.Zero, 0, Color.White);

    public void Bloom()
    {
        int w = glowA.Texture.Width, h = glowA.Texture.Height;
        void Pass(RenderTexture2D to, Texture2D from, Program with, Action set)
        {
            BeginTextureMode(to);
            BeginShaderMode(with.Shader);
            set();
            Copy(from, w, h);
            EndShaderMode();
            EndTextureMode();
        }
        Pass(glowA, scene.Texture, bright, () => bright.Set("lights", lights.Texture));
        Pass(glowB, glowA.Texture, blur, () => blur.Set("stride", new Vector2(1.6f / w, 0)));
        Pass(glowA, glowB.Texture, blur, () => blur.Set("stride", new Vector2(0, 1.6f / h)));
        Pass(glowB, glowA.Texture, blur, () => blur.Set("stride", new Vector2(3.4f / w, 0)));
        Pass(glowA, glowB.Texture, blur, () => blur.Set("stride", new Vector2(0, 3.4f / h)));
    }

    /// <summary>Lava is the height of its surface on screen, from 0 at the bottom to 1 at the top.</summary>
    public void Present(float time, float lava)
    {
        BeginShaderMode(final.Shader);
        final.Set("lights", lights.Texture);
        final.Set("bloom", glowA.Texture);
        final.Set("time", time % 1000);
        final.Set("lava", lava);
        final.Set("hurt", Hurt);
        final.Set("frost", Frost);
        final.Set("aspect", width / (float)height);
        final.Set("dim", Dim);
        Copy(scene.Texture, width, height);
        EndShaderMode();
    }

    /// <summary>Molten rock from its surface downward. Extra room above the surface holds the waves.</summary>
    public void Lava(Texture2D blank, float left, float right, float surface, float bottom, float time, float worldY)
    {
        if (surface - 14 > bottom) return;
        var box = new Rectangle(left, surface - 14, right - left, bottom - surface + 14);
        BeginShaderMode(molten.Shader);
        molten.Set("size", new Vector2(box.Width, box.Height));
        molten.Set("origin", new Vector2(left, worldY % 4000));
        molten.Set("time", time % 1000);
        molten.Set("frost", Frost);
        DrawTexturePro(blank, new(0, 0, 1, 1), box, Vector2.Zero, 0, Color.White);
        EndShaderMode();
    }

    void Release()
    {
        if (width == 0) return;
        foreach (var t in new[] { scene, lights, glowA, glowB }) UnloadRenderTexture(t);
    }

    public void Dispose()
    {
        Release();
        foreach (var p in new[] { bright, blur, final, molten }) UnloadShader(p.Shader);
    }
}
