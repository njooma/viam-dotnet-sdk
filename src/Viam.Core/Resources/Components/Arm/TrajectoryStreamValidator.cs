using System;
using System.Linq;
using Google.Protobuf.WellKnownTypes;
using Viam.Component.Arm.V1;

namespace Viam.Core.Resources.Components.Arm
{
    /// <summary>
    /// Enforces the trajectory contract of a <c>MoveThroughJointPositionsStreamed</c> call, one point at a time: the
    /// trajectory starts at time zero and from rest, point times strictly increase across the whole stream, and any
    /// constraints match the positions. One validator must see every point of a stream, in order.
    /// </summary>
    internal sealed class TrajectoryStreamValidator
    {
        private bool _seenFirst;
        private TimeSpan _lastTime;

        public void Check(TrajectoryPoint point)
        {
            var time = (point.Time ?? new Duration()).ToTimeSpan();
            if (!_seenFirst)
            {
                if (time != TimeSpan.Zero)
                    throw new ArgumentException("first trajectory point must have time zero");
            }
            else if (time <= _lastTime)
            {
                throw new ArgumentException("trajectory point times must strictly increase");
            }

            var positions = point.Positions?.Values.Count ?? 0;
            if (positions == 0)
                throw new ArgumentException("trajectory point must carry at least one position");

            var constraints = point.Constraints;
            if (constraints != null)
            {
                var velocities = constraints.Velocities?.Values ?? [];
                if (velocities.Count != positions)
                    throw new ArgumentException(
                        "trajectory point must carry one velocity per position when constraints are present");
                // The arm has to start from a standstill, so the first point may not ask for motion.
                if (!_seenFirst && velocities.Any(v => v != 0.0))
                    throw new ArgumentException("first trajectory point must start from rest (all velocities zero)");
                if (constraints.Accelerations != null && constraints.Accelerations.Values.Count != velocities.Count)
                    throw new ArgumentException(
                        "trajectory point must carry one acceleration per velocity when accelerations are present");
            }

            _seenFirst = true;
            _lastTime = time;
        }
    }
}
