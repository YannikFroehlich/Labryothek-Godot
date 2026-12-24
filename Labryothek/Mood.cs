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

    private void CreateMood()
    {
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
