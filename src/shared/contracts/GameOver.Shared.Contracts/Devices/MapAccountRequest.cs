using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Devices;

// A child ID maps and null unmaps. The property must be there, so a client mistake cannot unmap an account.
public sealed record MapAccountRequest([property: JsonRequired] Guid? ChildId);
