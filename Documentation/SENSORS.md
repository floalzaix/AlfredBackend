# Sensor values and history (CAP-01 / CAP-02)

Household members and administrators see each sensor's latest value,
unit and UTC measurement timestamp in the existing device/room cards.
The frontend displays timestamps in the browser's local timezone.
Offline sensors retain their last recorded values and original timestamps.

Sensor measurements are persisted when connected, refreshed, or sampled
by `SensorReadingBackgroundService` once per minute. Sampling runs even
when no dashboard is open. It observes the latest protocol state; it is
not a lossless record of every MQTT message between samples.

Apply the migration before starting this version:

```sh
dotnet ef database update --project backend.dal --startup-project backend.api
```

`GET /api/households/{householdId}/devices/{deviceId}/readings?period=24h`
returns `period`, `from`, `to`, and timestamped `readings`. Supported periods
are `24h` (default) and `7d`. Non-members and unknown devices receive 404;
non-sensor devices and invalid periods receive 400. An empty `readings`
array means no data was recorded during that period.

History includes only actual recorded samples. No historical data is
generated for the time before collection began. For bounded chart sizes,
the API retains the last sample of each metric per 5-minute bucket (24 h)
or 30-minute bucket (7 d). Device movement preserves history; deletion
cascades to its measurements.

MQTT state payloads may supply an optional UTC source timestamp:

```json
{"temperature":21.5,"humidity":45,"measuredAt":"2026-12-08T10:00:00Z"}
```

Without a valid `measuredAt`, the driver records the reception time. This
also applies to retained messages replayed on reconnect, so publishers
should send a source timestamp when original measurement time matters.
Simulation timestamps represent the time the simulated value was read.
