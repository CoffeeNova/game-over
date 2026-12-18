namespace GameOver.Shared.Policy.Limits;

/// <param name="Minutes">Granted minutes, at least 1.</param>
/// <param name="DeviceId">The PC the grant targets; <c>null</c> means all PCs of the child.</param>
public sealed record GrantedTime(int Minutes, Guid? DeviceId);
