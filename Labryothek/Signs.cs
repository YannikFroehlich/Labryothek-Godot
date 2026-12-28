using Godot;

namespace Labryothek;

/// <summary>
/// Two players cannot talk in the game, but show each other something: a sign that both see through all walls and on the map, where the player looks. On a ghost it is a warning.
/// </summary>
public partial class Main
{
    private const float SignSeconds = 8, SignFar = 16;

    private readonly MeshInstance3D signMark = new()
    {
        Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Mesh = new QuadMesh { Size = Vector2.One * 0.12f },
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true, DisableFog = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled, BillboardKeepScale = true, FixedSize = true
        }
    };
    private float signLeft, signAgain;

    private void GiveSign()
    {
        if (!PartnerPlays || signAgain > 0 || caughtTime >= 0 || wonTime >= 0)
            return;
        signAgain = 0.5f;
        var (at, ghost) = SignAim();
        Rpc(MethodName.Signed, at, ghost);
        ShowSign(at, ghost);
    }

    /// <summary>
    /// The ghost the player looks at, else the last free place that way.
    /// </summary>
    private (Vector3 At, bool Ghost) SignAim()
    {
        var ahead = -camera.Basis.Z;
        foreach (var its in new[] { figure, secondFigure })
            if (its is { Visible: true } && its.Position + Vector3.Up * 1.1f is var chest && (chest - camera.Position).Normalized().Dot(ahead) > 0.95f && InSight(chest))
                return (chest, true);
        var last = camera.Position;
        for (float far = 0.3f; far < SignFar; far += 0.1f)
        {
            var at = camera.Position + ahead * far;
            if (!Free(at.X, at.Z, 0.05f, over: true) || at.Y < FloorAt(at.X, at.Z) + 0.1f)
                break;
            last = at;
        }
        return (last, false);
    }

    [Rpc(MultiplayerApi.RpcMode.AnyPeer, TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void Signed(Vector3 at, bool ghost)
    {
        if (!PartnerPlays || Loading || plan == null || !at.IsFinite())
            return;
        (at.X, at.Z) = (Mathf.Clamp(at.X, 0, (float)plan.Wide), Mathf.Clamp(at.Z, 0, (float)plan.Deep));
        at.Y = Mathf.Clamp(at.Y, FloorAt(at.X, at.Z), FloorAt(at.X, at.Z) + 3);
        ShowSign(at, ghost);
        if (ghost)
            notice.Show("Your partner sees a ghost");
        else
            notice.Show("Look here", "A sign from your partner");
        chime.Play("menu_click");
        Rumble(ghost ? 0.6f : 0.3f, 0.15f);
    }

    private void ShowSign(Vector3 at, bool ghost)
    {
        signLeft = SignSeconds;
        signMark.Position = at;
        var color = new Color(ghost ? "ff4a3c" : "ff9d3c");
        var look = (StandardMaterial3D)signMark.MaterialOverride;
        (look.AlbedoTexture, look.AlbedoColor) = (Touch.Drawn(ghost ? "ghost" : "sign"), color);
        minimap.Sign = (new Vector2(at.X, at.Z), color);
        AnimateSign(0);
    }

    private void AnimateSign(float dt)
    {
        signAgain -= dt;
        signLeft -= dt;
        signMark.Visible = signLeft > 0;
        if (signLeft <= 0)
            minimap.Sign = null;
        float age = SignSeconds - signLeft;
        signMark.Scale = Vector3.One * (1 + 0.8f * Mathf.Exp(-age * 7) + 0.06f * Mathf.Sin(age * 5));
        signMark.Transparency = 1 - Mathf.Clamp(signLeft, 0, 1);
    }
}
