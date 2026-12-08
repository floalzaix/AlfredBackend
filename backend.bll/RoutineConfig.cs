/**
 * Typed routine settings (ROU-04 / ROU-07) bound from appsettings.
 */

//
//  Imports
//

namespace Backend.BLL;

using System.ComponentModel.DataAnnotations;

//
//  Config
//

public class RoutineConfig
{
    // Households have no time zone yet: schedules and time windows use
    // this one (IANA id, e.g. "Europe/Paris").
    [Required(ErrorMessage = "TimeZone is required in RoutineConfig")]
    public string TimeZone { get; set; } = "Europe/Paris";

    // How often schedules and thresholds are checked.
    [Range(5, 3600, ErrorMessage = "RoutineConfig.SchedulerIntervalSeconds must be between 5 and 3600")]
    public int SchedulerIntervalSeconds { get; set; } = 30;

    // A scheduled occurrence missed by more than this (server down) is
    // skipped instead of running late.
    [Range(1, 1440, ErrorMessage = "RoutineConfig.MissedRunGraceMinutes must be between 1 and 1440")]
    public int MissedRunGraceMinutes { get; set; } = 10;

    // ROU-08: number of runs returned by the history.
    [Range(1, 500, ErrorMessage = "RoutineConfig.HistoryLimit must be between 1 and 500")]
    public int HistoryLimit { get; set; } = 50;
}
