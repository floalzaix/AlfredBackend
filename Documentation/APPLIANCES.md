# Household appliances (EVO-03)

EVO-03 is marked "Won't" in Azure DevOps (real appliances use
proprietary protocols). It is implemented as **ordinary devices** of the
existing stack: catalog entries, protocol layer (simulated, or MQTT
through a bridge), commands, routines. No new route.

| Type | Readings | Commands (`POST …/devices/{id}/commands`) |
| --- | --- | --- |
| `Fridge` | `temperature`, `target`, `freezer` (°C) | `{"target": 1-8}` |
| `WashingMachine` | `cycle` (`idle`/`running`/`paused`/`finished`), `program`, `remaining` (min), `progress` (%) | `{"cycle":"Start","program":"Coton 40°"}`, `{"cycle":"Pause"}`, `Resume`, `Stop` |
| `Dishwasher` | same as the washing machine | same, with its own programs |

Programs (`ApplianceCatalog`, returned in `programs` of each catalog
entry): washing machine *Coton 40° (120 min), Synthétiques (90),
Délicat (60), Rapide 15' (15)*; dishwasher *Eco (180), Intensif 70°
(130), Auto (100), Rapide 45° (30)*. Names are case-insensitive.

Rules: a program is required to start and only allowed at start (400);
starting while a cycle runs, pausing when not running or resuming when
not paused -> 409; the fridge target is 1-8 °C (400). The simulated
machines run in real time, pause does not count, and a finished cycle
stays `finished` until the next start or stop.

## Routines

- **Scheduled start** (e.g. off-peak hours): schedule trigger + action
  `{"deviceId": "…", "cycle": "Start", "program": "Eco"}`.
- **When a machine finishes**: threshold trigger on `remaining`
  `Below 1` (the crossing fires once per cycle, ROU-07).
- **Only if a machine is idle**: condition `cycle` `Equals` `idle`.

## MQTT

Commands are published on `…/set` as `{"cycle":"start","program":"Eco"}`
or `{"target":4}`; the appliance (or a bridge) publishes its state on
`…/state` with the keys above. The cycle shown comes from the device,
not from the order sent.
