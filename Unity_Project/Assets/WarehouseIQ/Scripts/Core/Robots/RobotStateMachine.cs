using System.Collections.Generic;

namespace WarehouseIQ.Core
{
    /// <summary>Operational states of an autonomous mobile robot (AMR).</summary>
    public enum RobotState
    {
        Idle,
        Parking,
        TravelingToInventory,
        CollectingPackage,
        DeliveringPackage,
        ReturningToCharger,
        Charging,
        Waiting
    }

    /// <summary>
    /// Transition table for the robot finite state machine. Keeping the legal transitions in one
    /// table makes the behavior easy to read, draw as a diagram and unit test: any transition
    /// not listed here is a bug and is rejected by RobotAgent.ChangeState.
    /// </summary>
    public static class RobotStateMachine
    {
        private static readonly Dictionary<RobotState, RobotState[]> Allowed = new Dictionary<RobotState, RobotState[]>
        {
            { RobotState.Idle, new[] { RobotState.Parking, RobotState.TravelingToInventory, RobotState.ReturningToCharger } },
            { RobotState.Parking, new[] { RobotState.Idle, RobotState.TravelingToInventory, RobotState.ReturningToCharger, RobotState.Waiting } },
            { RobotState.TravelingToInventory, new[] { RobotState.CollectingPackage, RobotState.Waiting, RobotState.ReturningToCharger, RobotState.Idle } },
            { RobotState.CollectingPackage, new[] { RobotState.DeliveringPackage } },
            { RobotState.DeliveringPackage, new[] { RobotState.Idle, RobotState.ReturningToCharger, RobotState.Waiting } },
            { RobotState.ReturningToCharger, new[] { RobotState.Charging, RobotState.Waiting } },
            { RobotState.Charging, new[] { RobotState.Idle } },
            // Waiting resumes whatever the robot was doing, or gives up an unreachable pickup.
            { RobotState.Waiting, new[] { RobotState.TravelingToInventory, RobotState.DeliveringPackage, RobotState.ReturningToCharger, RobotState.Parking, RobotState.Idle } },
        };

        public static bool IsValidTransition(RobotState from, RobotState to)
        {
            if (from == to) return true;
            return Allowed.TryGetValue(from, out var targets) && System.Array.IndexOf(targets, to) >= 0;
        }

        public static IReadOnlyList<RobotState> TransitionsFrom(RobotState state) =>
            Allowed.TryGetValue(state, out var targets) ? targets : new RobotState[0];

        /// <summary>States where the robot is doing order work (counted as "busy" for utilization).</summary>
        public static bool IsProductive(RobotState logicalState) =>
            logicalState == RobotState.TravelingToInventory ||
            logicalState == RobotState.CollectingPackage ||
            logicalState == RobotState.DeliveringPackage;

        /// <summary>States in which the scheduler may hand the robot a new order.</summary>
        public static bool CanAcceptTask(RobotState state) =>
            state == RobotState.Idle || state == RobotState.Parking;

        public static string DisplayName(RobotState state)
        {
            switch (state)
            {
                case RobotState.Idle: return "Idle";
                case RobotState.Parking: return "Parking";
                case RobotState.TravelingToInventory: return "To Inventory";
                case RobotState.CollectingPackage: return "Collecting";
                case RobotState.DeliveringPackage: return "Delivering";
                case RobotState.ReturningToCharger: return "To Charger";
                case RobotState.Charging: return "Charging";
                case RobotState.Waiting: return "Waiting";
                default: return state.ToString();
            }
        }
    }
}
