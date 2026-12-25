using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The parts of the house (<see cref="Core.Realm"/>): water stands in the cellar, in the attic boards creak.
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

    private void FloodCellar()
    {
        boards.Clear();
        water = null;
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
        wet.PitchScale = (float)GD.RandRange(0.9, 1.1);
        wet.Play($"splash{GD.RandRange(1, 3)}");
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
            effects.Play($"creak{GD.RandRange(1, 3)}");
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
        if (water == null)
            return;
        water.SetShaderParameter("now", time);
        dripIn -= dt;
        if (dripIn > 0)
            return;
        dripIn = (float)GD.RandRange(1.5, 6);
        drip.Position = new Vector3(x + (float)GD.RandRange(-6.0, 6), 1, z + (float)GD.RandRange(-6.0, 6));
        drip.Play($"drip{GD.RandRange(1, 3)}", (float)GD.RandRange(0.85, 1.2));
    }
}
