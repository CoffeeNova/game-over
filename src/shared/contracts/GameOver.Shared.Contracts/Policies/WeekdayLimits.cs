using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Policies;

// Minutes per weekday, null for unlimited. Every day is required: a missing one must not silently mean unlimited.
public sealed record WeekdayLimits(
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Monday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Tuesday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Wednesday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Thursday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Friday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Saturday,
    [property: JsonRequired, Range(LimitFields.MinMinutes, LimitFields.MaxMinutes)] int? Sunday
);
