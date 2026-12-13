namespace GameOver.Families.Application.Callers;

public sealed record CallerClaims(Guid? ParentId, Guid? DeviceId, Guid? DeviceFamilyId);
