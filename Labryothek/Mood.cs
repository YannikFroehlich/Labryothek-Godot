using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The mood of the library: mist over the floor, dust in the air, air that gets colder where the ghost is, and the echo of large rooms.
/// </summary>
public partial class Main
{
    private const int Specks = 420;
    private const float FogDensity = 0.04f;
    private readonly ShaderMaterial mist = new() { Shader = GD.Load<Shader>("res://mist.gdshader") };
    private readonly FogVolume mistPlace = new() { Shape = RenderingServer.FogVolumeShape.Box, Size = new Vector3(13, 1.6f, 13) };
    private readonly AudioEffectReverb echo = new() { Damping = 0.65f, Spread = 1, Hipass = 0.12f, PredelayMsec = 35 };
    private readonly AudioEffectLowPassFilter muffled = new() { CutoffHz = 20000 };
    private float chill, wide; // 0..1: how close the ghost is; how large the room is

    /// <summary>
    /// The renderer for phones knows no ambient occlusion, no volumetric fog and no indirect light: the air in front of the camera does their work there.
    /// </summary>
    private static readonly bool Handy = RenderingServer.GetCurrentRenderingMethod() == "mobile";
    private readonly ShaderMaterial air = new() { Shader = GD.Load<Shader>("res://air.gdshader"), RenderPriority = (int)Material.RenderPriorityMin }; // below fire and glass
    private readonly MeshInstance3D airPlace = new() { Mesh = new QuadMesh(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -500, Vector3.One * 1000), IgnoreOcclusionCulling = true, Visible = false };
    private readonly OmniLight3D bounce = new() { OmniRange = 7, OmniAttenuation = 0.45f, LightSpecular = 0, Visible = false }; // what walls and ceiling throw back

    private void ApplyAir()
    {
        if (!Handy)
            return;
        int fog = (int)options["fog"], corners = (int)options["ssao"];
        air.SetShaderParameter("steps", fog switch { 0 => 0, 1 => 5, _ => 9 });
        air.SetShaderParameter("looks", corners switch { 0 => 0, 1 => 7, _ => 14 });
        airPlace.Visible = fog + corners > 0;
        bounce.Visible = options["ssil"] > 0;
        GetWindow().ContentScaleMode = options["native"] > 0 ? Window.ContentScaleModeEnum.CanvasItems : Window.ContentScaleModeEnum.Viewport; // else the whole picture is 900 lines high, texts too
    }

    private void CreateMood()
    {
        airPlace.MaterialOverride = air;
        AddChild(airPlace);
        AddChild(bounce);
        mistPlace.Material = mist;
        AddChild(mistPlace);
        var dust = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, InstanceCount = Specks, Mesh = new QuadMesh { Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://dust.gdshader") } } };
        var random = new Random(5);
        for (int i = 0; i < Specks; i++)
        {
            dust.SetInstanceTransform(i, Transform3D.Identity);
            dust.SetInstanceCustomData(i, new Color(random.NextSingle(), random.NextSingle(), random.NextSingle(), random.NextSingle()));
        }
        AddChild(new MultiMeshInstance3D // the shader puts them round the camera
        {
            Multimesh = dust, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new Aabb(Vector3.One * -500, Vector3.One * 1000), IgnoreOcclusionCulling = true
        });
        foreach (string bus in new[] { Sounds.Effects, Sounds.Ghost, Sounds.Ambience })
        {
            int index = AudioServer.GetBusIndex(bus);
            if (bus != Sounds.Ambience)
                AudioServer.AddBusEffect(index, echo);
            if (bus != Sounds.Effects)
                AudioServer.AddBusEffect(index, muffled);
        }
    }

    /// <summary>
    /// The two beats in the sound of the heart, as they fade.
    /// </summary>
    private static float Beat(float at) => Mathf.Max(Mathf.Exp(-11 * at), at >= 0.2f ? 0.7f * Mathf.Exp(-11 * (at - 0.2f)) : 0);

    /// <param name="near">0..1: how close the ghost is.</param>
    private void AnimateMood(float dt, float near)
    {
        float Soft(float from, float to, float speed) => Mathf.Lerp(from, to, 1 - Mathf.Exp(-speed * dt));
        chill = Soft(chill, near, 1.6f);
        mistPlace.Position = new Vector3(x, ground + 0.7f, z);
        mist.SetShaderParameter("ground", ground);
        mist.SetShaderParameter("thick", 0.95f + 0.35f * chill);
        // The air is never the same for long
        environment.VolumetricFogDensity = FogDensity * (1.05f + 0.5f * unrest.GetNoise1D(time * 0.12f + 900) + 0.15f * chill);
        // A strong fire is yellow, a weak one red
        float heat = Mathf.Clamp(lantern.LightEnergy / 1.5f, 0, 1.2f);
        lantern.LightColor = heroLight.LightColor = new Color(1, 0.62f, 0.32f).Lerp(new Color(1, 0.82f, 0.58f), heat);
        if (Handy)
        {
            air.SetShaderParameter("fire", lantern.Position);
            air.SetShaderParameter("glow", lantern.LightColor);
            air.SetShaderParameter("strength", lantern.LightEnergy);
            air.SetShaderParameter("ground", ground);
            air.SetShaderParameter("thick", 1.05f + 0.5f * unrest.GetNoise1D(time * 0.12f + 900) + 0.35f * chill);
            bounce.Position = camera.Position + new Vector3(Mathf.Sin(yaw) * 0.9f, 0.35f, -Mathf.Cos(yaw) * 0.9f);
            (bounce.LightColor, bounce.LightEnergy) = (lantern.LightColor, lantern.LightEnergy * 0.24f * options["ssil"]);
        }
        lens.SetShaderParameter("chill", chill * options["fear"]);
        lens.SetShaderParameter("pulse", heart.VolumeDb > -40 ? Beat((float)heart.GetPlaybackPosition()) : 0);

        // Large rooms answer, a wardrobe swallows everything
        bool hall = !InMenu && plan != null ? plan.RoomAt(x, z) is { Tall: true } : !InMenu && cells.TryGetValue((game.Player.X, game.Player.Y), out var here) && game.TopOf(here) - here.Level > 1;
        wide = Soft(wide, hall ? 1 : 0, 2);
        bool shut = !InMenu && game.PlayerHidden && hideout.Doors != null;
        echo.RoomSize = 0.45f + 0.4f * wide;
        echo.Wet = shut ? 0.02f : 0.09f + 0.16f * wide;
        muffled.CutoffHz = Soft(muffled.CutoffHz, shut ? 900 : 20000, 6);
    }
}
