using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// The ghosts of a maze: none, one of the three, or in the nightmare Ansgar and Tilda together. <see cref="GameLogic.Ghost"/> is the first one, the second one only exists in the nightmare.
/// </summary>
public partial class Main
{
    private Ghost? second;
    private Phantom? secondFigure;           // null = there is only one
    private BrassFigure? brassFigure;
    private GhostFigure? secondGhostFigure;  // kept for all mazes, as the first one
    private float secondSpotted, secondCalm;
    private Phantom? caughtBy;
    private float dreadDark; // seconds the ghosts stand still because they have the partner

    private bool Nightmare => second != null;

    private IEnumerable<Ghost> Ghosts => new[] { game.Ghost, second }.OfType<Ghost>();

    /// <summary>
    /// The ghost that is nearest to the player.
    /// </summary>
    private Phantom? Closest => figure == null || secondFigure == null ? figure : Distance(secondFigure) < Distance(figure) ? secondFigure : figure;

    private bool Hunted => Ghosts.Any(g => g.Mood == GhostMood.Hunting);
    private bool Startled => spotted > 0 || secondSpotted > 0;

    /// <summary>
    /// Something the ghosts hear.
    /// </summary>
    private void Noise(float atX, float atZ, double reach)
    {
        if (Guest)
            Rpc(MethodName.HearNoise, atX, atZ, reach);
        else
            foreach (var ghost in Ghosts)
                ghost.Hear(atX, atZ, reach);
    }

    private void CreateGhosts()
    {
        foreach (var one in new Phantom?[] { ghostFigure, secondGhostFigure, brassFigure }.OfType<Phantom>().Where(f => f.GetParent() != null))
            RemoveChild(one); // silent, too
        (caughtTime, caughtBy, dreadDark) = (-1, null, 0);
        WarnAgain();
        figure = game.Ghost is { } first ? Appear(first, first.Clockwork ? brassFigure ??= NewFigure<BrassFigure>() : ghostFigure ??= NewFigure<GhostFigure>(), on => (spotted, calmFor) = on, () => calmFor) : null;
        secondFigure = second != null ? Appear(second, secondGhostFigure ??= NewFigure<GhostFigure>(), on => (secondSpotted, secondCalm) = on, () => secondCalm) : null;
    }

    /// <summary>
    /// Each ghost screams and stands still again before it comes: nobody is caught at the start without a warning.
    /// </summary>
    private void WarnAgain() => (spotted, calmFor, secondSpotted, secondCalm) = (0, 0, 0, 0);

    private T NewFigure<T>() where T : Phantom, new()
    {
        var made = new T();
        made.Stepped += strength =>
        {
            strength *= Mathf.Clamp(1 - Distance(made) / 6, 0, 1);
            shake = Math.Max(shake, strength);
            if (strength > 0.05f)
                Rumble(strength * 0.5f, 0.1f);
        };
        return made;
    }

    private Phantom Appear(Ghost ghost, Phantom its, Action<(float, float)> startle, Func<float> calm)
    {
        if (its is GhostFigure old)
            old.Blind = ghost.Blind;
        its.Forget();
        AddChild(its);
        var last = ghost.Mood;
        ghost.MoodChanged += mood =>
        {
            (var before, last) = (last, mood);
            if (mood == GhostMood.RunDown)
                run = run with { Outstared = true };
            if (mood != GhostMood.Hunting || before == GhostMood.Watched)
                return;
            run = run with { Seen = true };
            if (calm() > 0)
                return;
            startle((SpottedSeconds, SpottedSeconds + CalmSeconds));
            its.Scream(SpottedSeconds);
            Rumble(0.6f, 0.4f);
            shake = 1;
        };
        return its;
    }

    private void UpdateGhost(float dt)
    {
        dreadDark -= dt;
        Haunt(game.Ghost, figure, ref spotted, ref calmFor, dt);
        if (caughtTime < 0)
            Haunt(second, secondFigure, ref secondSpotted, ref secondCalm, dt);
    }

    private void Haunt(Ghost? ghost, Phantom? its, ref float startled, ref float calm, float dt)
    {
        if (ghost == null || its == null)
            return;
        Vector3 At() => new((float)ghost.X, (float)ghost.Y, (float)ghost.Z);
        if (GhostWaits(ghost))
        {
            its.Animate(dt, At(), (float)ghost.Facing, GhostMood.Listening);
            its.Visible = true;
            return;
        }
        calm -= dt;
        startled -= dt;
        // The one who opened the game leads the ghosts for both
        if (startled <= 0 && dreadDark <= 0 && !Guest)
            switch (ghost.Update(dt, Prey()))
            {
                case 0:
                    Catch(its);
                    return;
                case 1:
                    dreadDark = CaughtSeconds + 2; // until the partner is back at the start and says so (ResetGhosts), or they would be caught twice
                    RpcId(partnerId, MethodName.CaughtYou, ghost == second);
                    break;
            }
        its.Prey = ghost.Blind ? null : camera.Position;
        if (its is BrassFigure brass)
            (brass.Wound, brass.StarFalls) = ((float)ghost.Wound, StarFalls);
        its.Animate(dt, At(), (float)ghost.Facing, ghost.Mood);
        // Behind the walls and too far for its light to come round a corner: not drawn (its sounds go on)
        its.Visible = Distance(its) < 8 || InSight(its.Position + Vector3.Up * EyeHeight);
    }

    /// <summary>
    /// Whom the ghosts are after: the player, and their partner.
    /// </summary>
    private List<Ghost.Prey> Prey()
    {
        var all = new List<Ghost.Prey> { new(x, z, sneaking, fuel <= 0, game.PlayerHidden, Watching) };
        if (PartnerPlays)
            all.Add(new(partner.At.X, partner.At.Z, partner.Sneaks, partner.Dark, partner.Hidden, partner.Watches));
        return all;
    }

    /// <summary>
    /// Whether the player sees the one of brass at this moment: any part of him that is wide enough, not behind a corner, and near enough for the light.
    /// </summary>
    private bool Watching
    {
        get
        {
            if (figure is not BrassFigure || game.PlayerHidden || Distance(figure) > (fuel > 0 || StarFalls ? 14 : 4))
                return false;
            var aside = ((figure.Position - camera.Position) with { Y = 0 }).Normalized().Cross(Vector3.Up) * 0.13f;
            return new[] { Vector3.Zero, aside, -aside }.Any(s => InSight(figure.Position + s + Vector3.Up * EyeHeight) && new[] { 0.3f, 0.8f, 1.15f }.Any(high => camera.IsPositionInFrustum(figure.Position + s + Vector3.Up * high)));
        }
    }

    private void Catch(Phantom its)
    {
        caught++;
        caughtTime = 0;
        caughtBy = its;
        locks.Stop();
        DropLighter();
        taking = -1;
        if ((game.PlayerHidden || hideTime >= 0) && hideout.Doors is { } doors)
            doors.Open = true; // torn open
        (hideTime, dip, crawl) = (-1, 0, 0);
        caughtYaw = yaw;
        caughtFrom = its.Position;
        scare.Play("ghost_jumpscare");
        Rumble(1, 0.7f);
    }
}
