using System.Runtime.CompilerServices;

// Lets the edit-mode tests set up order states directly (e.g. a completed order with a chosen time).
[assembly: InternalsVisibleTo("WarehouseIQ.Tests.EditMode")]
