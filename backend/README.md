# SOC Casemanagement – backend

API in C# en ASP.NET Core (.NET 10). Starten en testen staat in de [README in de hoofdmap](../README.md).

## Structuur

| Map | Inhoud |
|---|---|
| `Features/` | Endpoints, gegroepeerd per onderdeel (alerts, cases, accounts, overdracht, dashboards) |
| `Models/` | Databasemodellen |
| `Data/` | `SocDbContext`, configuraties en testgegevens |
| `Migrations/` | Databasemigraties |
| `Services/` | Gedeelde logica: inloggen, klantscheiding, tijdlijn en ontvangst van alerts |
| `Hubs/` | Realtime updates via SignalR |

## Goed om te weten

- In Development staat Swagger op `/swagger`.
- `TenantId` komt altijd uit het token of de API-key, nooit uit het verzoek.
- Tijden worden in UTC opgeslagen en verstuurd.
- Een klant krijgt 404 op alles wat niet van hem is. Een medewerker zonder recht krijgt 403.
- Data Protection-sleutels moeten bewaard blijven. Zonder die sleutels zijn opgeslagen 2FA-geheimen onleesbaar.
