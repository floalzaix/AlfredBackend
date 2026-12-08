# MQTT devices (APP-07)

Devices whose catalog protocol is **MQTT** (e.g. "Prise connectée avec
mesure") can be real devices talking to an MQTT broker. The other
protocols stay simulated (APP-04). The API and the UI do not change:
status and values come from the protocol layer (`IDeviceProtocol`).

## Enable it

MQTT is **disabled by default**; MQTT devices are then simulated.

```bash
docker compose up -d mqtt                     # local Mosquitto on 127.0.0.1:1883
export MqttConfig__Enabled=true               # or appsettings / user-secrets
dotnet run --project backend.api
```

| Setting | Default | Notes |
| --- | --- | --- |
| `MqttConfig:Enabled` | `false` | Turns the MQTT driver on |
| `MqttConfig:Host` / `Port` | `localhost` / `1883` | Broker address |
| `MqttConfig:Username` / `Password` | — | Secrets: user-secrets or env only |
| `MqttConfig:TopicPrefix` | `alfred` | No `#` / `+` |
| `MqttConfig:ClientId` | `alfred-backend` | Must be unique on the broker |
| `MqttConfig:ReconnectDelaySeconds` | `5` | Retry delay when the broker is down |

The backend keeps one connection, reconnects on its own and logs a
warning while the broker is unreachable (it never blocks startup).

## Topics

A device is identified by its **Alfred device id** (returned by
`POST /households/{id}/devices`). The device, or a bridge such as
Zigbee2MQTT / Node-RED, publishes **retained** messages:

| Topic | Payload |
| --- | --- |
| `alfred/devices/{deviceId}/availability` | `online` or `offline` (set `offline` as MQTT last will) |
| `alfred/devices/{deviceId}/state` | JSON object of values |

Alfred publishes the commands of CTL-01 to CTL-03 (not retained) on:

| Topic | Payload (only the values to change) |
| --- | --- |
| `alfred/devices/{deviceId}/set` | `{"power": true}`, `{"brightness": 40}`, `{"color": "#FF8800"}`, `{"position": 100}` |

The device applies it and publishes its new `state`. Alfred shows the
sent value at once; the next `state` message stays the source of truth.
A command to an offline device is refused (409), and so is a command
while the broker is unreachable.

State values: `true` / `false` become `on` / `off`; numbers and
strings are kept. Known keys get a unit: `temperature` / `target` (°C),
`brightness` / `position` / `humidity` (%), `consumption` (W).

A device that never published is **offline**. Without an availability
message, a received state means online. When offline, the last
values are still shown.

## Try it by hand

```bash
ID=<device id>
mosquitto_pub -r -t "alfred/devices/$ID/availability" -m online
mosquitto_pub -r -t "alfred/devices/$ID/state" -m '{"power": true, "consumption": 42}'
# GET /api/households/{householdId}/devices -> "Online", power "on", consumption 42 W
mosquitto_sub -t "alfred/devices/$ID/set"   # see the commands sent from the UI
mosquitto_pub -r -t "alfred/devices/$ID/availability" -m offline
```

## Not covered yet

- Zigbee, Z-Wave, Wi-Fi and Matter devices are still simulated; they
  can be brought in through a bridge that follows the topics above.
