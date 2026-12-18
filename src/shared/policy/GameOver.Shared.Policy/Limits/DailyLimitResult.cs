using GameOver.Shared.Policy.Days;

namespace GameOver.Shared.Policy.Limits;

public union DailyLimitResult(DailyLimitEvaluation, UnknownTimeZoneError);
