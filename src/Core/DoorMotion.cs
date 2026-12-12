using System;

namespace SeamlessIVA.Core
{
    /// <summary>What happened this step, for sounds.</summary>
    public enum DoorEvent { None, StartedOpening, StartedClosing, FinishedOpening, FinishedClosing }

    /// <summary>
    /// A door's swing: position 0 (shut) to 1 (fully open), moving toward the wanted state at a constant rate with
    /// eased angles. Pure state, so it can be saved, tested and replayed.
    /// </summary>
    public class DoorMotion
    {
        public double Position;      // 0..1
        public bool WantOpen;
        public double OpenSeconds = 1.5;
        public double OpenAngle = 100; // degrees at Position 1

        public bool IsShut => Position <= 0 && !WantOpen;
        public bool IsFullyOpen => Position >= 1 && WantOpen;
        public bool IsMoving => WantOpen ? Position < 1 : Position > 0;

        /// <summary>Eased angle in degrees: slow start and stop, like a damped hinge.</summary>
        public double Angle => OpenAngle * Ease(Position);

        public static double Ease(double t)
        {
            t = Math.Max(0, Math.Min(1, t));
            return t * t * (3 - 2 * t);
        }

        public DoorEvent Request(bool open)
        {
            if (open == WantOpen) return DoorEvent.None;
            WantOpen = open;
            if (open && Position < 1) return DoorEvent.StartedOpening;
            if (!open && Position > 0) return DoorEvent.StartedClosing;
            return DoorEvent.None;
        }

        public DoorEvent Step(double dt)
        {
            if (dt <= 0 || OpenSeconds <= 0)
            {
                if (OpenSeconds <= 0)
                {
                    double target = WantOpen ? 1 : 0;
                    if (Position != target)
                    {
                        Position = target;
                        return WantOpen ? DoorEvent.FinishedOpening : DoorEvent.FinishedClosing;
                    }
                }
                return DoorEvent.None;
            }
            double rate = dt / OpenSeconds;
            if (WantOpen && Position < 1)
            {
                Position = Math.Min(1, Position + rate);
                if (Position >= 1) return DoorEvent.FinishedOpening;
            }
            else if (!WantOpen && Position > 0)
            {
                Position = Math.Max(0, Position - rate);
                if (Position <= 0) return DoorEvent.FinishedClosing;
            }
            return DoorEvent.None;
        }

        /// <summary>Jump straight to a state (loading a save, or the editor).</summary>
        public void Set(bool open)
        {
            WantOpen = open;
            Position = open ? 1 : 0;
        }
    }
}
