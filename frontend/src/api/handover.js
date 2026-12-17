// Overdrachtsrapport: US-22 en US-23.
// Backend (Emma): GET /api/handover-reports/active-shift en POST /api/handover-reports/{id}/items.
import { isLive } from '../config'
import { http } from './http'
import { emit, EVENTS } from './realtime'
import { getDb, mutate, nextId, delay, clone, ValidationError } from './mock/db'
import { assertEmployee } from './mock/scope'
import { currentShift, previousShift } from '../lib/shifts'

// Hulpfunctie voor mock-modus: zorgt dat er een rapport voor de huidige dienst bestaat
function ensureCurrentReport(db) {
  const shift = currentShift()
  // Zoek een bestaand rapport op basis van de starttijd van deze shift
  let report = db.handoverReports.find((r) => r.startsAt === shift.startsAt)
  if (!report) {
    // Nog geen rapport voor deze dienst: maak een nieuw leeg rapport aan
    report = { id: nextId('handoverReport'), shift: shift.name, startsAt: shift.startsAt, endsAt: shift.endsAt, items: [] }
    db.handoverReports.push(report)
  }
  return report
}

// Haalt het actieve overdrachtsrapport, eventueel vorig rapport en open cases op
export async function getShiftOverview() {
  // Live-modus: haalt de gegevens op van het .NET-backend endpoint
  if (isLive) {
    return http('/api/handover-reports/active-shift')
  }

  // Mock-modus: simuleer netwerkvertraging en controleer medewerkerrechten
  await delay()
  assertEmployee()
  const current = mutate(ensureCurrentReport)
  const db = getDb()
  const previousStart = previousShift(new Date(current.startsAt)).startsAt
  const previous = db.handoverReports.find((r) => r.startsAt === previousStart) ?? null
  // US-22 AC 3: open cases van de shift voorgesteld
  const suggestedOpenCases = db.cases
    .filter((c) => c.status !== 'Gesloten')
    .map((c) => ({ id: c.id, title: c.title, tenantName: db.tenants.find((t) => t.id === c.tenantId)?.name }))
  return clone({ current, previous, suggestedOpenCases, tenants: db.tenants.map((t) => ({ id: t.id, name: t.name })) })
}

// Haalt de lijst met overdrachtsrapporten op
export async function listReports() {
  if (isLive) return http('/api/handover-reports')

  // Mock-modus: geef alle mock-rapporten gesorteerd van nieuw naar oud terug
  await delay()
  assertEmployee()
  return clone([...getDb().handoverReports].sort((a, b) => new Date(b.startsAt) - new Date(a.startsAt)))
}

// Voegt een nieuw overdrachtsitem toe aan een rapport en seint andere UI-delen in
export async function addHandoverItem(reportId, { category, text, clientId, linkedCaseIds }) {
  // Live-modus: controleer op lege tekst en verstuur het item naar de backend
  if (isLive) {
    if (!text?.trim()) throw new ValidationError('Beschrijf wat de volgende ploeg moet weten.')
    const created = await http(`/api/handover-reports/${reportId}/items`, {
      method: 'POST',
      // Zet clientId om naar een getal als die is ingevuld, anders null
      body: { category, text: text.trim(), clientId: clientId ? Number(clientId) : null, linkedCaseIds },
    })
    // Laat luisterende componenten weten dat het overdrachtsrapport is aangepast
    emit(EVENTS.HandoverUpdated, { reportId })
    return created
  }

  // Mock-modus: valideer invoer en bewaar het item in de lokale mock-database
  await delay()
  const user = assertEmployee()
  if (!text.trim()) throw new ValidationError('Beschrijf wat de volgende ploeg moet weten.')
  mutate((db) => {
    const report = db.handoverReports.find((r) => r.id === reportId)
    report.items.push({
      id: nextId('handoverItem'), category, text: text.trim(), author: user.name,
      createdAt: new Date().toISOString(), clientId: clientId || null, linkedCaseIds: linkedCaseIds || [],
    })
  })
  // Verstuur realtime update-event voor de mock-UI
  emit(EVENTS.HandoverUpdated, { reportId })
}