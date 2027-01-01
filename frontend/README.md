# SOC Casemanagement – frontend

React (Vite) single page application voor het SOC-casemanagementplatform.
Voortgebouwd op de basisopzet van Thomas (branch `Thomas`).

## Starten

```bash
cd frontend
npm install
npm run dev          # http://localhost:5173
```

Zonder backend werkt alles met demodata. Log in met een van de demo-accounts op het inlogscherm.

**Tip voor de demo:** open twee browservensters. Log in het ene in als SOC-analist en in het andere als
klantviewer (Jeroen de Wit, Gemeente Voorbeeldstad). Berichten, statuswijzigingen en nieuwe alerts verschijnen
dan binnen een paar seconden in het andere venster, zonder te verversen. Met Alt+Shift+D open je
de demobediening om een alert te simuleren en de demodata terug te zetten (doe dat vlak voor de demo, zodat de
SLA-timers weer verschillende kleuren hebben). Die bediening werkt alleen op demodata; in live-modus gebruik je de
simulator van de backend.

## Koppeling met de backend

De Vite-dev-server stuurt `/api` en `/hubs` door naar de backend (`vite.config.js`). Daardoor is er voor
development geen CORS-configuratie nodig. Kopieer `.env.example` naar `.env.local` om het adres of de modus aan te passen.

| Instelling | Betekenis |
|---|---|
| `VITE_BACKEND_URL` | Adres van de .NET-API, standaard `https://localhost:7181` |
| `VITE_API_MODE=mock` | Alle schermen gebruiken demodata (standaard) |
| `VITE_API_MODE=live` | De applicatie werkt met de backend en de database |

Het **inlogformulier** roept altijd de echte backend aan (US-02):
`POST /api/login`, `POST /api/register` en `POST /api/register/verify` (QR-code voor 2FA via `/setup-2fa`).
Is de backend niet bereikbaar, dan meldt het scherm dat en kun je een demo-account gebruiken.

### Welke functie gebruikt welk endpoint

Alle API-aanroepen staan in `src/api/`. Iedere functie heeft een `isLive`-tak voor het echte endpoint en een
mock-tak voor de demomodus.

| Bestand | Endpoints | User stories |
|---|---|---|
| `auth.js` | `/api/login`, `/api/register`, `/api/register/verify`, `/api/account-invitations/setup` | US-02, US-04 |
| `alerts.js` | `/api/alerts`, `/api/alerts/{id}/close`, `/promote`, `/matching-cases`, `/link`, `/api/cases/national-incident` | US-06 t/m US-10 |
| `cases.js` (SOC) | `/api/cases`, `/api/cases/{id}` met `/timeline`, `/notes`, `/messages`, `/observables`, `/playbook`, `/files`, `/details`, `/status`, `/claim`, `/assign`, `/close-false-positive`, en `/api/cases/colleagues` | US-09, US-11 t/m US-21, US-27 |
| `cases.js` (klant) | `/api/portal/cases`, `/api/portal/cases/{id}`, `/timeline`, `/api/portal/tenant` | US-24, US-25, US-26, US-29 |
| `handover.js` | `/api/handover-reports`, `/active-shift`, `/{id}/items` | US-22, US-23 |
| `stats.js` | `/api/stats/engineering`, `/api/stats/management` | US-30, US-31 |
| `users.js` | `/api/accounts`, `/tenants`, `/{id}/deactivate`, `/{id}/reactivate` | US-04 |
| `users.js` (meldingen) | geen, alleen demodata | US-28 |

Accountuitnodigingen bevatten in live-modus een eenmalige setuplink die zeven dagen geldig is. Deel deze
veilig met de medewerker; de link stelt het wachtwoord in en start daarna de bestaande 2FA-setup.
Er is nog geen mailservice geconfigureerd.

Realtime: `src/api/realtime.js` gebruikt dezelfde eventnamen als `backend/Hubs/SocHubEvents.cs`
(`AlertReceived`, `CaseUpdated`, `MessageReceived`, …). In live-modus loopt dit via SignalR op `/hubs/soc`, in
mock-modus via een BroadcastChannel tussen tabs.

## Schermen per rol

| Rol | Schermen |
|---|---|
| SOC-analist | Alerts, Cases, Case-detail, Overdracht |
| Security engineer | + Detectieregels (US-30) |
| Manager | + Management (US-31), Accounts (US-04) |
| Accountmanager | Cases (lezen en klantcontact), Overdracht |
| Klantviewer | Klantportaal: mijn incidenten, voortgang, berichten, eindrapport (meldingen alleen in demomodus) |

Menu-items zonder recht worden niet getoond (US-03). De echte afscherming (403/404) blijft de taak van de backend.

## Structuur

```
src/
  api/          API-functies (live + mock), realtime, demo-store (api/mock)
  auth/         sessie (per tab) en AuthContext
  components/   AppShell (zijbalk met SLA-timer), Toasts, kleine UI-onderdelen
  lib/          SLA-regels, datums, shifts, hooks
  pages/        schermen; pages/portal = klantportaal
```
