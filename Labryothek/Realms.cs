using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The parts of the house (<see cref="Core.Realm"/>): water stands in the cellar, in the attic boards creak, over the observatory stars fall.
/// </summary>
public partial class Main
{
    private const float WaterHigh = 0.075f;

    private Realm drawnRealm; // of a maze from the level builder
    private Realm Realm => learning ? Realm.Library : code?.Realm ?? drawnRealm;

    private readonly AudioStreamPlayer wet = new() { Bus = Sounds.Effects };
    private readonly AudioStreamPlayer3D drip = new() { Bus = Sounds.Ambience, MaxDistance = 14, UnitSize = 3 };
    private ShaderMaterial? water;
    private float dripIn;
    private bool onBoard;
    private readonly List<(Spot At, Node3D Board)> boards = new();

    private const float StarGlows = 3.4f, StarFades = 1.3f;
    private DirectionalLight3D? sky; // null = no sky over this maze
    private float starIn, starAge, starCourse;
    private bool starSeen;

    private bool StarFalls => sky != null && starAge < Ghost.StarSeconds;

    /// <summary>
    /// How bright the falling star is at the moment, 0 to 1.
    /// </summary>
    private float StarLight => sky == null ? 0 : Mathf.SmoothStep(0, 0.5f, starAge) * (1 - Mathf.SmoothStep(StarFades, StarGlows, starAge));

    private void DressRealm()
    {
        boards.Clear();
        water = null;
        sky = null;
        onBoard = false;
        if (plan == null)
            return;
        if (Realm == Realm.Cellar)
        {
            water = new ShaderMaterial { Shader = GD.Load<Shader>("res://water.gdshader") };
            level.AddChild(new MeshInstance3D
            {
                Mesh = new PlaneMesh { Size = new Vector2((float)plan.Wide, (float)plan.Deep), Material = water }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
                Position = new Vector3((float)plan.Wide / 2, WaterHigh, (float)plan.Deep / 2)
            });
        }
        if (Realm == Realm.Observatory)
        {
            // What little light the stars give comes through the roof. Always there, so nothing new has to be prepared when one of them falls
            sky = new DirectionalLight3D { LightColor = new Color(0.62f, 0.78f, 1), LightVolumetricFogEnergy = 0, SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly };
            level.AddChild(sky);
            (starIn, starAge, starSeen) = ((float)GD.RandRange(20.0, 40), 99, false);
        }
        var random = new Random(3);
        foreach (var at in plan.Creaks)
        {
            // Two short boards that stick out a little, paler than the others
            var board = new Node3D { Position = new Vector3((float)at.X, FloorAt((float)at.X, (float)at.Z), (float)at.Z), Rotation = new Vector3(0, (random.NextSingle() - 0.5f) * 0.5f, 0) };
            var carpenter = new Carpenter(random);
            foreach (int side in new[] { -1, 1 })
                carpenter.Box(MazeMesh.Wood, new Transform3D(new Basis(Vector3.Back, 0.05f * side) * new Basis(Vector3.Right, (random.NextSingle() - 0.5f) * 0.05f), new Vector3(0, 0.012f, side * 0.115f)),
                    new(-0.3f, -0.01f, -0.1f), new(0.3f, 0.02f, 0.1f), 0, 1.75f, 0.006f);
            board.AddChild(new MeshInstance3D { Mesh = carpenter.Build() });
            level.AddChild(board);
            boards.Add((at, board));
        }
    }

    private void Splash()
    {
        if (Realm != Realm.Cellar)
            return;
        wet.VolumeDb = sprinting ? 0 : sneaking ? -14 : -6;
        wet.Vary("splash", 3);
        water?.SetShaderParameter("step_at", new Vector3(x, time, z));
    }

    /// <summary>
    /// A loose board gives way under the foot: everybody hears it, sneaking or not.
    /// </summary>
    private void StepOnBoards()
    {
        bool now = plan?.CreaksAt(x, z) == true;
        if (now && !onBoard)
        {
            effects.Vary("creak", 3);
            Noise(x, z, Realms.CreakNoise);
            var (_, board) = boards.MinBy(b => (b.At - new Spot(x, z)).Length);
            var tween = board.CreateTween();
            tween.TweenProperty(board, "position:y", FloorAt(x, z) - 0.02f, 0.08);
            tween.TweenProperty(board, "position:y", FloorAt(x, z), 0.5).SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
        }
        onBoard = now;
    }

    private void AnimateRealm(float dt)
    {
        AnimateSky(dt);
        if (water == null)
            return;
        water.SetShaderParameter("now", time);
        dripIn -= dt;
        if (dripIn > 0)
            return;
        dripIn = (float)GD.RandRange(1.5, 6);
        drip.Position = new Vector3(x + (float)GD.RandRange(-6.0, 6), 1, z + (float)GD.RandRange(-6.0, 6));
        drip.Vary("drip", 3, (float)GD.RandRange(0.85, 1.2));
    }

    private void AnimateSky(float dt)
    {
        if (sky == null)
            return;
        starIn -= dt;
        if (starIn <= 0 && !Guest)
        {
            float way = (float)GD.RandRange(0, Mathf.Tau);
            if (PartnerPlays)
                Rpc(MethodName.StarFell, way);
            StarFell(way);
        }
        starAge += dt;
        float light = StarLight;
        (Vector2 along, float gone) = (Vector2.Right.Rotated(starCourse), Mathf.Clamp(starAge / StarGlows, 0, 1));
        // From where the star is: it rises on one side and goes down on the other
        sky.Rotation = new Vector3(-Mathf.Lerp(0.5f, Mathf.Pi - 0.5f, gone), Mathf.Atan2(-along.X, -along.Y), 0);
        sky.LightEnergy = 0.012f + 0.85f * light;
        MazeMesh.Dome.SetShaderParameter("fall", gone < 1 ? gone : -1);
        MazeMesh.Dome.SetShaderParameter("shine", light);
        foreach (var (arm, speed) in maze!.Planets)
            arm.RotateY(speed * dt);
    }

    /// <summary>
    /// A star falls and lights up the whole maze for a moment. Balthasar has to begin his count anew.
    /// </summary>
    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void StarFell(float way)
    {
        if (sky == null || Loading || !float.IsFinite(way))
            return;
        (starIn, starAge, starCourse) = ((float)GD.RandRange(40.0, 80), 0, way);
        MazeMesh.Dome.SetShaderParameter("course", way);
        chime.Play("star_fall");
        if (game.Ghost is not { Clockwork: true } ghost)
            return;
        ghost.StarFalls();
        if (!starSeen)
            notice.Show("A star falls", "Balthasar looks after it and begins to count anew");
        starSeen = true;
    }
}
