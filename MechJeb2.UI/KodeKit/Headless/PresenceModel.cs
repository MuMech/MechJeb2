#if !CSHARP_7_3
#nullable disable
#endif
using System;

namespace KodeKit.Headless
{
    /// <summary>Where a <see cref="PresenceModel"/> is: not there, coming in, there, going out.</summary>
    public enum PresencePhase { Hidden, Entering, Shown, Exiting }

    /// <summary>
    /// The timing of something that comes and goes (ui-sdk's <c>presence</c>), without Unity: a panel that fades in, a toast that slides
    /// out. It owns no object and no clock: the host hands the time in (<see cref="Show"/>, <see cref="Hide"/>, <see cref="Tick"/>)
    /// and draws <see cref="Progress"/>. KodeKit's <c>Presence.Fade</c> and <c>Presence.Slide</c> draw it on a CanvasGroup. The clock is
    /// the host's, and the model's <see cref="Show"/>, <see cref="Hide"/> and <see cref="Tick"/> must all read the same one: the view
    /// ticks it with <c>Time.unscaledTime</c>, so a caller of the model's own <see cref="Show"/> passes that time, or calls the view's
    /// <c>Show()</c> and <c>Hide()</c>, which do.
    /// <list type="bullet">
    /// <item>The phase is <see cref="PresencePhase.Hidden"/> at first. <see cref="Show"/> starts Entering and <see cref="Hide"/>
    /// Exiting; each does nothing, and says false, when the object is already going that way or there.</item>
    /// <item><see cref="Progress"/> is how much is there, 0 (not there) to 1 (there), eased (a smooth step) from a straight line of
    /// time that takes <see cref="Duration"/> for the whole way. A <see cref="Show"/> or <see cref="Hide"/> half way turns round from
    /// where it is, at the same speed: it takes only as long as the rest of the way.</item>
    /// <item><see cref="Present"/> is true until the exit ends: the host keeps the object (and draws it) while it is, and may drop it
    /// when it is false.</item>
    /// <item><see cref="Animations"/> is off by default (an animation in a flight window is the host's choice): <see cref="Show"/>
    /// and <see cref="Hide"/> then jump to Shown and Hidden at once, and no phase lasts a frame. Turning it off while a phase runs
    /// finishes it.</item>
    /// <item><see cref="Tick"/> moves the progress and ends a phase when its time is over; it says whether the progress or the
    /// phase changed, and does nothing, and allocates nothing, when no phase runs.</item>
    /// <item><see cref="Changed"/> is raised when the phase or the progress moves, so a view that sleeps between phases wakes for a
    /// <see cref="Show"/> and sleeps after the last <see cref="Tick"/>.</item>
    /// </list>
    /// </summary>
    [NotAWidget("helper: the timing of an object that comes and goes")]
    public sealed class PresenceModel
    {
        float duration = 0.15f;
        double linear, from, since;
        PresencePhase phase = PresencePhase.Hidden;
        bool animations;

        /// <summary>How long the whole way takes, in seconds (at least 0.01; 0.15 by default).</summary>
        public float Duration
        {
            get => duration;
            set => duration = value < 0.01f ? 0.01f : value;
        }

        /// <summary>Whether the phases take time. Off by default: they jump.</summary>
        public bool Animations
        {
            get => animations;
            set
            {
                if (value == animations) return;
                animations = value;
                if (!animations) Finish();
            }
        }

        public PresencePhase Phase => phase;

        /// <summary>Whether the object is there or coming (Entering or Shown): what the host last asked for.</summary>
        public bool Shown => phase == PresencePhase.Entering || phase == PresencePhase.Shown;

        /// <summary>Whether the object must still be kept: any phase but Hidden.</summary>
        public bool Present => phase != PresencePhase.Hidden;

        /// <summary>Whether a phase runs (Entering or Exiting): the host ticks while it does.</summary>
        public bool Animating => phase == PresencePhase.Entering || phase == PresencePhase.Exiting;

        /// <summary>How much is there, 0 to 1, eased.</summary>
        public float Progress => (float)Ease(linear);

        /// <summary>The phase or the progress changed.</summary>
        public event Action Changed;

        /// <summary>The smooth step of <paramref name="t"/> (0 to 1).</summary>
        public static double Ease(double t) => t <= 0 ? 0 : t >= 1 ? 1 : t * t * (3 - 2 * t);

        /// <summary>Starts coming in at <paramref name="now"/> (seconds, any steady clock). False when it is there or coming.</summary>
        public bool Show(double now)
        {
            if (Shown) return false;
            if (!animations)
            {
                Set(PresencePhase.Shown, 1);
                return true;
            }
            Begin(PresencePhase.Entering, now);
            return true;
        }

        /// <summary>Starts going out at <paramref name="now"/>. False when it is not there or going.</summary>
        public bool Hide(double now)
        {
            if (!Present || phase == PresencePhase.Exiting) return false;
            if (!animations)
            {
                Set(PresencePhase.Hidden, 0);
                return true;
            }
            Begin(PresencePhase.Exiting, now);
            return true;
        }

        void Begin(PresencePhase to, double now)
        {
            // a turn round half way starts from where the time says it is, not from the last tick
            if (Animating)
            {
                double t = Math.Max(0, (now - since) / duration);
                linear = Math.Max(0, Math.Min(1, phase == PresencePhase.Entering ? from + t : from - t));
            }
            from = linear;
            since = now;
            phase = to;
            Changed?.Invoke();
        }

        /// <summary>
        /// The time is <paramref name="now"/>: moves the progress, and ends the phase when the way is done (Entering becomes Shown,
        /// Exiting becomes Hidden). True when the progress or the phase changed. Nothing while no phase runs.
        /// </summary>
        public bool Tick(double now)
        {
            if (!Animating) return false;
            double t = (now - since) / duration;
            if (t < 0) t = 0;
            double target = phase == PresencePhase.Entering ? 1 : 0;
            double next = phase == PresencePhase.Entering ? from + t : from - t;
            if (phase == PresencePhase.Entering ? next >= 1 : next <= 0)
            {
                Set(phase == PresencePhase.Entering ? PresencePhase.Shown : PresencePhase.Hidden, target);
                return true;
            }
            if (next == linear) return false;
            linear = next;
            Changed?.Invoke();
            return true;
        }

        void Finish()
        {
            if (phase == PresencePhase.Entering) Set(PresencePhase.Shown, 1);
            else if (phase == PresencePhase.Exiting) Set(PresencePhase.Hidden, 0);
        }

        void Set(PresencePhase to, double progress)
        {
            phase = to;
            linear = progress;
            Changed?.Invoke();
        }
    }
}
