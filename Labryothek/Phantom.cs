using Godot;
using Labryothek.Core;

namespace Labryothek;

/// <summary>
/// What a <see cref="Ghost"/> looks and sounds like. Where it is and what it wants comes from there.
/// </summary>
public abstract partial class Phantom : Figure
{
    /// <summary>
    /// The eyes of whom it is after, in the world.
    /// </summary>
    public Vector3? Prey { get; set; }

    /// <summary>
    /// Raised with every heavy step (0..1: how heavy).
    /// </summary>
    public event Action<float>? Stepped;

    protected void Step(float strength) => Stepped?.Invoke(strength);

    /// <summary>
    /// The sound that never stops, for the subtitles; null = it is silent.
    /// </summary>
    public abstract string? Murmur { get; }

    protected static AudioStreamPlayer3D Speaker(float reach, float volume, float size) =>
        new() { MaxDistance = reach, VolumeDb = volume, UnitSize = size, Bus = Sounds.Ghost, Position = new Vector3(0, 1.2f, 0) };

    /// <summary>
    /// It has found somebody and stands there for that long before it comes.
    /// </summary>
    public abstract void Scream(float seconds);

    /// <summary>
    /// For a new maze: calm, and wherever it is put next.
    /// </summary>
    public abstract void Forget();

    /// <summary>
    /// One frame: put the figure where the ghost is and move it according to its mood.
    /// </summary>
    /// <param name="facing">As in the core: 0 = north (-Z), clockwise.</param>
    public abstract void Animate(float dt, Vector3 place, float facing, GhostMood mood);

    /// <summary>
    /// It has the player.
    /// </summary>
    /// <param name="progress">0 = where it stood, 1 = right in your face.</param>
    public abstract void Lunge(float dt, Vector3 from, Vector3 camera, float progress);
}
