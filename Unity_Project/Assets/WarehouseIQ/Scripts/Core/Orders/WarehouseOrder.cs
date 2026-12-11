namespace WarehouseIQ.Core
{
    public enum OrderPriority
    {
        Normal = 0,
        High = 1
    }

    public enum OrderStatus
    {
        /// <summary>Waiting in the queue for a robot.</summary>
        Pending,
        /// <summary>Assigned to a robot that is driving to the shelf.</summary>
        Assigned,
        /// <summary>Package is on a robot heading to the shipping dock.</summary>
        InTransit,
        Completed
    }

    /// <summary>A customer order for one package that must be moved from a shelf to a shipping dock.</summary>
    public sealed class WarehouseOrder
    {
        public int Id { get; }
        public string Code => "ORD-" + Id.ToString("0000");
        public StorageLocation PackageLocation { get; }
        public GridPosition Destination { get; }
        public int DestinationDockIndex { get; }
        public OrderPriority Priority { get; internal set; }
        /// <summary>True when the player manually expedited this order.</summary>
        public bool ExpeditedByPlayer { get; internal set; }
        public float CreatedAt { get; }
        public float Deadline { get; }
        public OrderStatus Status { get; internal set; }
        public int AssignedRobotId { get; internal set; } = -1;
        public float AssignedAt { get; internal set; } = -1f;
        public float PickedAt { get; internal set; } = -1f;
        public float CompletedAt { get; internal set; } = -1f;
        public int TimesReassigned { get; internal set; }

        public WarehouseOrder(int id, StorageLocation packageLocation, GridPosition destination, int dockIndex,
            OrderPriority priority, float createdAt, float deadline)
        {
            Id = id;
            PackageLocation = packageLocation;
            Destination = destination;
            DestinationDockIndex = dockIndex;
            Priority = priority;
            CreatedAt = createdAt;
            Deadline = deadline;
            Status = OrderStatus.Pending;
        }

        public bool IsCompleted => Status == OrderStatus.Completed;
        public bool IsOverdueAt(float time) => !IsCompleted && time > Deadline;
        public bool WasDeliveredLate => IsCompleted && CompletedAt > Deadline;
        public float FulfillmentTime => IsCompleted ? CompletedAt - CreatedAt : -1f;
        public float DeadlineWindow => Deadline - CreatedAt;
    }
}
