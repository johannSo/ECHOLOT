namespace Echolot.Game.Spikes;

/// <summary>Shader code shared by the spikes.</summary>
public static class Shaders
{
    /// <summary>
    /// White or coloured Lambert surface after the plan's rule 2: sun in light(), the rest in EMISSION.
    /// The two lamps are uniforms with the formula of LAMP_GLSL (src/render/shared.ts).
    /// </summary>
    public const string Lambert = """
        shader_type spatial;
        render_mode ambient_light_disabled, fog_disabled, specular_disabled;
        global uniform vec3 uSunColor;
        uniform vec3 uAlb = vec3(1.);
        uniform vec3 uLampPos0; uniform vec3 uLampPos1; uniform vec3 uLampDir0; uniform vec3 uLampDir1;
        uniform vec3 uLampCol0; uniform vec3 uLampCol1; uniform vec2 uLampCos = vec2(.95, .88);
        varying vec3 wp;
        vec3 lamp(vec3 pos, vec3 dir, vec3 col, vec3 p, vec3 n) {
            vec3 d = pos - p; float r2 = dot(d, d) + .05; vec3 L = d / sqrt(r2);
            float s = smoothstep(uLampCos.y, uLampCos.x, dot(-L, dir));
            return col * (s * s / r2) * max(dot(n, L), 0.);
        }
        void vertex() { wp = (MODEL_MATRIX * vec4(VERTEX, 1.)).xyz; }
        void fragment() {
            vec3 n = normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.)).xyz);
            ALBEDO = vec3(0.); SPECULAR = 0.; ROUGHNESS = 1.;
            EMISSION = uAlb / PI * (lamp(uLampPos0, uLampDir0, uLampCol0, wp, n) + lamp(uLampPos1, uLampDir1, uLampCol1, wp, n));
        }
        void light() {
            if (LIGHT_IS_DIRECTIONAL) SPECULAR_LIGHT += uSunColor * uAlb / PI * max(dot(NORMAL, LIGHT), 0.) * ATTENUATION;
        }
        """;

    /// <summary>Flat colour with an exact near/z depth, although the engine's matrix has a finite far plane.</summary>
    public const string FlatPosition = """
        shader_type spatial;
        render_mode unshaded, fog_disabled, shadows_disabled;
        uniform vec3 uCol;
        void vertex() {
            POSITION = PROJECTION_MATRIX * (MODELVIEW_MATRIX * vec4(VERTEX, 1.));
            if (!IN_SHADOW_PASS) POSITION.z = .05;
        }
        void fragment() { ALBEDO = uCol; }
        """;
}
