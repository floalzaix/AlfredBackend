# Routines (ROU-01 to ROU-09)

A routine reads **"When <trigger>, if <conditions>, then <actions>"**.

| Part | Options |
| --- | --- |
| Trigger | `Manual`; `Schedule` (`time` HH:mm + `days`, empty = every day); `SensorThreshold` (`deviceId`, `readingKey`, `Above`/`Below`, `value`) |
| Conditions (ROU-09, all must hold) | `DeviceValue` (`deviceId`, `readingKey`, `Above`/`Below`/`Equals`, `value`); `TimeWindow` (`from`, `to`, may wrap over midnight) |
| Actions (≥ 1, run in order) | `deviceId` + `power` / `brightness` / `color` / `position` (same rules as CTL) |

Routes (under `/api/households/{householdId}/routines`): `GET`, `POST`,
`GET|PUT|DELETE /{id}`, `PATCH /{id}/status`, `POST /{id}/run`,
`GET /{id}/runs`. Members list, run and read the history; admins
create, edit, delete and enable / disable (403 for members). Non-members
get 404.

## Automatic runs

`RoutineSchedulerBackgroundService` calls the BLL every
`RoutineConfig:SchedulerIntervalSeconds` (30 s):

- **Schedule (ROU-04)**: local time in `RoutineConfig:TimeZone`
  (`Europe/Paris`; households have no time zone yet). Each occurrence is
  claimed in the database before running, so it runs **once**, even
  with several servers. An occurrence missed for more than
  `MissedRunGraceMinutes` (server down) is skipped, and one before the
  routine was created / changed / re-enabled never runs.
- **Threshold (ROU-07)**: runs on the **crossing** only (below -> above
  for `Above`). It is re-armed when the value goes back. The first
  reading only records the side; offline sensors change nothing.
- **Disabled routines (ROU-06)** never run automatically but **can still
  be run by hand** (product choice; easy to change in
  `RoutineService.RunManuallyAsync`).

## Results and history (ROU-03, ROU-08)

Each run stores its date, origin (`Manual`, `Schedule`, `Threshold`),
status (`Success`, `PartialFailure`, `Failure`, `ConditionsNotMet`) and
one result per action (device, success, message). A failing action
(offline device…) does not stop the others.

## Deleting a device (APP-06)

Its actions are removed from the routines; a trigger or condition on
it is kept without device and therefore never fires / never holds.
