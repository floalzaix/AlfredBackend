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

# Scenes (ROU-10)

A scene arranges **2 to 64 lights** in **1D** (`Line`: a strip, in
order) or **2D** (`Grid`: `columns` per row, filled row by row) and gives
each position a color:

| Effect | Result |
| --- | --- |
| `Solid` | every light gets `primaryColor` |
| `Gradient` | `primaryColor` -> `secondaryColor` along the strip; in a grid `Horizontal`, `Vertical` or `Diagonal` |
| `Alternate` | every other light in 1D, checkerboard in 2D |
| `Radial` (grid only) | `primaryColor` at the center -> `secondaryColor` at the corners |

`brightness` (0-100) applies to all lights; 0 turns them off. Color
lights get the color; white lights get a brightness following the
color's lightness so the pattern still shows.

Routes (under `/api/households/{householdId}/scenes`): `GET`, `POST`,
`POST /preview` (colors without saving), `GET|PUT|DELETE /{id}`,
`POST /{id}/apply`. Members list, preview and apply; admins create,
edit and delete (403 for members); non-members get 404.

**Coordinated**: `apply` sends all the commands at the same time
(`Task.WhenAll`, protocol layer only) and returns one result per light;
an offline light fails alone. The colors come from `ScenePattern`, a
pure function shared by the preview and the application. Deleting a
light removes it from its scenes. Animated scenes (a wave moving over
time) are not covered yet.
