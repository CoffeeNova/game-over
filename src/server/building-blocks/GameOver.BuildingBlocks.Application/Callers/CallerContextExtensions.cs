namespace GameOver.BuildingBlocks.Application.Callers;

public static class CallerContextExtensions
{
    extension(ICallerContext caller)
    {
        // The authorization policy guarantees the caller kind, so anything else is a programming error.
        public Guid RequiredParentId =>
            caller.Caller is ParentCaller parent
                ? parent.ParentId
                : throw new InvalidOperationException("The caller must be a parent.");

        public Guid RequiredDeviceId =>
            caller.Caller is DeviceCaller device
                ? device.DeviceId
                : throw new InvalidOperationException("The caller must be a device.");

        public bool IsMemberOf(Guid familyId) => caller.Caller is ParentCaller && caller.FamilyIds.Contains(familyId);
    }
}
