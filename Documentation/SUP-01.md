# SUP-01 — Manage the compatible device catalog

Platform administrators can create, edit and deactivate catalog entries.
This extends the Device feature introduced by APP-01 to APP-06.

## Authorization

The existing global `User.Role = "Admin"` is the platform administrator
(superadmin in the user story). Catalog management reuses the `Admin`
policy, including the active-JTI check. `HouseholdMember.Role = Admin`
only grants household privileges; it does not grant catalog management.
Public registration still creates `User` accounts. No public promotion
endpoint or automatic administrator account is introduced.

## API

All paths below are relative to `/api` and require a bearer token.

| Method | Path | Purpose | Success |
| --- | --- | --- | --- |
| GET | `/admin/device-catalog` | List active and inactive entries | 200 |
| POST | `/admin/device-catalog` | Create an active entry | 201 |
| PUT | `/admin/device-catalog/{entryId}` | Replace metadata; preserve active status | 200 |
| PATCH | `/admin/device-catalog/{entryId}` | Set active status | 200 |

POST and PUT body:

```json
{"name":"White lamp","manufacturer":"Maker","type":"Light","protocol":"Zigbee"}
```

PATCH body to deactivate:

```json
{"isActive":false}
```

Management responses include `id`, `name`, `manufacturer`, `type`,
`protocol`, `supportsColor` and `isActive`. The create / update body
accepts an optional `supportsColor` (default `false`, CTL-02); it is
only kept for `Light` entries. Names and manufacturers are required,
limited to 100 characters and trimmed. Type and protocol must be valid
existing `DeviceType` / `DeviceProtocol` values. Missing or invalid
fields return 400; missing entries return 404. Anonymous requests return
401. Household administrators and ordinary users return 403 for all
management operations. Revoked platform administrator tokens return 403.

The existing `GET /devices/catalog` continues to expose only active
entries with its unchanged APP-01 response. Deactivation is idempotent,
keeps connected devices and prevents new connections (409). No DELETE
operation is added. No database migration is needed: `CompatibleDevice`
and `IsActive` already exist on the reference branch.

## Validation

- Service tests: `DeviceCatalogServiceTests`.
- HTTP integration tests: `DeviceCatalogIntegrationTests`, using the
  existing SQLite-backed factory and real authentication pipeline.
- Run `dotnet build backend.sln` and `dotnet test backend.sln`.

The frontend management screen is available at `/admin/device-catalog`.
`GET /auth/me` and profile rename responses now include the global
`role` for navigation and the client guard. API authorization remains
authoritative: exposing the role does not grant privileges.
