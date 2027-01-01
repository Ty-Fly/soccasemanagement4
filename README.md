# soccasemanagement4

## Opdracht omschrijving

Een Security Operations Centre (SOC) bewaakt systemen van organisaties op signalen van aanvallen en
reageert wanneer er iets verdachts wordt gevonden. Een Managed Security Service Provider (MSSP) biedt zo’n
SOC als dienst aan meerdere klantorganisaties tegelijk. Daardoor kunnen bijvoorbeeld verschillende
organisaties vanuit één SOC worden gemonitord door dezelfde analisten en binnen hetzelfde 24/7-rooster.
Het werk van het SOC komt binnen als alerts vanuit de securitytooling van klanten. Veel alerts blijken ruis te
zijn. De overgebleven alerts moeten worden beoordeeld, onderzocht en waar nodig opgevolgd. Daarbij gaat
het onder andere om triage, onderzoek, het opvragen van logs, het controleren van verdachte IP-adressen,
filehashes of domeinen, het correleren van eerdere alerts en het ondersteunen van containment samen met
de klant.<br><br>
De opdrachtgever gebruikt nu een IT-helpdeskticketsysteem van het moederbedrijf. Dat systeem is ontworpen
voor reguliere IT-meldingen, maar past slecht bij incident response. Het kent geen observables, geen goede
manier om meerdere alerts aan dezelfde inbraak te koppelen, geen duidelijke plek voor bewijsmateriaal, geen
herbruikbare playbooks, geen tenancy-model en geen bruikbare API. Daardoor vindt het echte onderzoek nu
plaats in spreadsheets en mondelinge overdrachten, terwijl achteraf alleen een samenvatting in het ticket
wordt gezet.<br><br>

De opdrachtgever wil daarom een werkend platform voor incident-casemanagement laten ontwikkelen. Het
systeem moet geen gewoon ticketsysteem met securitytermen worden, maar een applicatie die aansluit op de
manier waarop incident response in een SOC werkt. Het platform moet alerts uit externe bronnen kunnen
ingesten, deze kunnen laten triageren, relevante alerts kunnen promoveren tot onderzoeken en vastleggen
wat er is gevonden en gedaan. Die informatie moet gestructureerd genoeg zijn om overdracht mogelijk te
maken en later teruggevonden te kunnen worden.<br><br>
Een belangrijk uitgangspunt is dat de opdrachtgever meerdere klantorganisaties bedient. Er geldt daarom een
strikte scheiding tussen klanten: klant A mag nooit informatie van klant B kunnen zien. Ook spelen SLA’s een
rol, omdat contractueel is vastgelegd hoe snel werkzaamheden moeten worden opgepakt en afgehandeld.<br><br>
De centrale vraag van het project is:<br><br>
<b>
Hoe kan een veilig, onderhoudbaar en gestructureerd casemanagementplatform worden ontwikkeld
waarmee een MSSP SOC alerts kan verwerken, onderzoeken kan uitvoeren en incidentkennis duurzaam
kan vastleggen voor meerdere strikt gescheiden klantorganisaties?
</b>

## Onderdelen

| Map | Inhoud |
|---|---|
| `backend/` | API in C# en ASP.NET Core (.NET 10), Entity Framework Core, SQL Server en SignalR |
| `frontend/` | Webapplicatie in JavaScript met React en Vite |
| `backend.tests/` | Tests van de backend (xUnit) |
| `frontend/tests/` | Tests van de frontend (Node test runner) |
| `docs/archief/` | Oudere notities over de integratie, alleen ter naslag |

## Lokaal starten

Nodig: .NET 10 SDK, Node.js en SQL Server Express.

**1. Backend**

```bash
cd backend
dotnet run --launch-profile https
```

De API draait op `https://localhost:7181`. Bij de eerste start worden de database en de testgegevens aangemaakt.
De standaardverbinding is `.\SQLEXPRESS`. Gebruik je een andere server, stel die dan alleen voor jezelf in:

```bash
dotnet user-secrets set "ConnectionStrings:Default" "<jouw connectionstring>"
```

**2. Frontend**, in een tweede terminal

```bash
cd frontend
npm install
npm run dev
```

Kopieer `frontend/.env.example` naar `frontend/.env.local` en zet `VITE_API_MODE=live` om met de backend te werken.
Met `mock` draait de frontend op demodata, zonder backend. Open daarna `http://localhost:5173`.

**3. Simulator (optioneel).** Deze stuurt elke 15 seconden een alert, alleen in de ontwikkelomgeving:

```bash
cd backend
dotnet user-secrets set "AlertSimulator:Enabled" "true"
```

## Tests

```bash
dotnet test backend.tests
node --test frontend/tests/*.test.js
```

`TenantIsolationTests` controleert op ieder beveiligd endpoint dat klant A niets van klant B kan zien (US-01).
`RoleAccessTests` controleert per rol welke endpoints zijn toegestaan (US-03).
Voor de tests is geen SQL Server nodig.

## Branches

- `main`: opgeleverde versie
- `Dev`: integratiebranch
- per user story of fix een eigen branch, met een pull request naar `Dev`

## Bekende beperkingen

- US-28 (notificatievoorkeuren, webhook en e-mail) heeft geen backend. Het scherm is alleen zichtbaar in de demomodus.
- Er is geen mailserver gekoppeld. De manager deelt de uitnodigingslink voor een nieuw account zelf.
