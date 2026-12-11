namespace WarehouseIQ.Core
{
    /// <summary>A charging pad. Only one robot can be assigned to a pad at a time.</summary>
    public sealed class ChargingStation
    {
        public int Index { get; }
        public GridPosition Cell { get; }
        public int AssignedRobotId { get; private set; } = -1;
        public bool IsFree => AssignedRobotId < 0;
        public float EnergyDelivered { get; internal set; }

        public ChargingStation(int index, GridPosition cell)
        {
            Index = index;
            Cell = cell;
        }

        public bool TryAssign(int robotId)
        {
            if (!IsFree && AssignedRobotId != robotId) return false;
            AssignedRobotId = robotId;
            return true;
        }

        public void Release(int robotId)
        {
            if (AssignedRobotId == robotId) AssignedRobotId = -1;
        }
    }
}
