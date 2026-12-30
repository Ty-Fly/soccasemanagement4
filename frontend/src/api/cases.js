
// Cases: US-11 t/m US-21 en US-27.
import { isLive } from '../config'
import { http } from './http'
import { emit, EVENTS } from './realtime'
import { getDb, mutate, nextId, delay, clone, ConflictError, ValidationError, NotFoundError } from './mock/db'
import { assertEmployee, assertVisible, currentUser, scoped } from './mock/scope'
import { PLAYBOOKS } from './mock/playbooks'
import { accessCaseFile } from './mock/caseFileStore'
import { NIST_STATUSES, nistLabel } from '../lib/format'

const MAX_FILE = 25 * 1024 * 1024

function enrich(db, c) {
  const tenant = db.tenants.find((t) => t.id === c.tenantId)
  const assignee = db.users.find((u) => u.id === c.assignedToUserId)
  return { ...c, tenantName: tenant?.name, tenant, assignedToName: assignee?.name ?? null, alertCount: db.alerts.filter((a) => a.caseId === c.id).length }
}

function addEntry(db, c, type, content, user, extra = {}) {
  const entry = {
    id: nextId('entry'), tenantId: c.tenantId, caseId: c.id, type, content,
    authorUserId: user?.userId ?? null, authorName: user?.name ?? 'Systeem',
    isInternal: true, direction: null, createdAt: new Date().toISOString(), ...extra,
  }
  db.timeline.push(entry)
  return entry
}

// GET /api/cases (Nuseema, US-12/US-14)
export async function listCases({ includeClosed = false } = {}) {
  if (isLive) {
    assertEmployee()
    const cases = await http(`/api/cases${includeClosed ? '?includeClosed=true' : ''}`)
    const receivedAt = Date.now()
    return cases.map((c) => {
      const serverTime = new Date(c.serverTimeUtc).getTime()
      return {
        ...c,
        serverTimeOffsetMs: Number.isFinite(serverTime) ? serverTime - receivedAt : 0,
        tenant: c.tenant ?? { id: c.tenantId, name: c.tenantName },
        assignedTo: c.assignedTo ?? (c.assignedToUserId ? { id: c.assignedToUserId, name: c.assignedToName } : null),
      }
    })
  }
  await delay()
  assertEmployee()
  const db = getDb()
  return clone(
    db.cases
      .filter((c) => (includeClosed ? !c.historical : c.status !== 'Gesloten'))
      .map((c) => enrich(db, c)),
  )
}

export async function getCase(id) {
  if (isLive) {
    const [detail, observables, playbook, files] = await Promise.all([
      http(`/api/cases/${id}`),
      http(`/api/cases/${id}/observables`),
      http(`/api/cases/${id}/playbook`),
      http(`/api/cases/${id}/files`),
    ])
    return {
      ...detail, ...playbook, observables, files,
      tenant: detail.tenant ?? { id: detail.tenantId, name: 'Onbekende klant' },
    }
  }
  await delay(80)
  const db = getDb()
  const c = assertVisible(db.cases.find((x) => x.id === id))
  const alerts = db.alerts.filter((a) => a.caseId === id)
  const seen = new Map()
  for (const a of alerts) {
    for (const o of a.observables || []) {
      const key = `${o.type}|${o.value}`
      if (!seen.has(key)) seen.set(key, { ...o, alertIds: [a.id] })
      else seen.get(key).alertIds.push(a.id)
    }
  }
  return clone({ ...enrich(db, c), alerts, observables: [...seen.values()], playbookDef: PLAYBOOKS[c.playbook?.key] ?? PLAYBOOKS.overig })
}

export async function getTimeline(caseId) {
  if (isLive) {
    const prefix = currentUser()?.role === 'Client' ? '/api/portal/cases' : '/api/cases'
    return http(`${prefix}/${caseId}/timeline`)
  }
  await delay(60)
  const db = getDb()
  assertVisible(db.cases.find((x) => x.id === caseId))
  const client = currentUser().role === 'Client'
  return clone(
    db.timeline
      .filter((e) => e.caseId === caseId && (!client || !e.isInternal))
      .sort((a, b) => new Date(a.createdAt) - new Date(b.createdAt)),
  )
}

// GET /api/cases/colleagues (US-11)
export async function listColleagues() {
  if (isLive) return http('/api/cases/colleagues')
  await delay(40)
  return clone(getDb().users.filter((u) => u.role !== 'Client' && u.active))
}

// PATCH /api/cases/{id}/claim  (Filip, US-11)
export async function claimCase(id) {
  if (isLive) return http(`/api/cases/${id}/claim`, { method: 'PATCH' })
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    if (c.status === 'Gesloten') throw new ConflictError('Gesloten case kan niet worden opgepakt.')
    if (c.assignedToUserId) throw new ConflictError('Case is al toegewezen aan een behandelaar.')
    c.assignedToUserId = user.userId
    addEntry(db, c, 'AssigneeChange', `Case opgepakt door ${user.name}.`, user)
  })
  emit(EVENTS.CaseAssigned, { caseId: id, assignedToUserId: user.userId })
}

// PATCH /api/cases/{id}/assign  (Filip, US-11)
export async function assignCase(id, userId) {
  if (isLive) return http(`/api/cases/${id}/assign`, { method: 'PATCH', body: { userId } })
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    const target = db.users.find((u) => u.id === userId)
    if (!c || !target) throw new NotFoundError()
    if (target.role === 'Client') throw new ValidationError('Een case kan niet aan een klant worden toegewezen.')
    c.assignedToUserId = target.id
    addEntry(db, c, 'AssigneeChange', `Case overgedragen aan ${target.name}.`, user)
  })
  emit(EVENTS.CaseAssigned, { caseId: id, assignedToUserId: userId })
}

// PATCH /api/cases/{id}/close-false-positive (US-09). In live-modus stuurt de backend het realtime-event.
export async function closeCaseAsFalsePositive(id) {
  if (isLive) return http(`/api/cases/${id}/close-false-positive`, { method: 'PATCH' })
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    const now = new Date().toISOString()
    c.status = 'Gesloten'
    c.isFalsePositive = true
    c.closedAt = now
    for (const a of db.alerts.filter((x) => x.caseId === id)) {
      a.status = 'FalsePositive'
      a.closedAt = now
    }
    addEntry(db, c, 'StatusChange', 'Case gesloten als false positive.', user)
  })
  emit(EVENTS.CaseClosed, { caseId: id, isFalsePositive: true })
}

// US-22 / US-17: triage, classificatie en impact
export async function updateCaseDetails(id, { triage, classification, impact }) {
  if (isLive) {
    const updated = await http(`/api/cases/${id}/details`, {
      method: 'PATCH',
      body: { triage, classification, impact },
    })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return updated
  }

  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    const changes = []
    if (classification !== c.classification) changes.push(`classificatie: ${classification || '–'}`)
    if (impact !== c.impact) changes.push(`impact: ${impact || '–'}`)
    Object.assign(c, { triage, classification, impact })
    if (changes.length) addEntry(db, c, 'Other', `Triage bijgewerkt (${changes.join(', ')}).`, user, { isInternal: false })
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// US-17 AC 1–3: vaste volgorde, Containment vereist classificatie en impact
// PATCH /api/cases/{id}/status. In live-modus stuurt de backend het realtime-event.
export async function changeStatus(id, status) {
  if (isLive) return http(`/api/cases/${id}/status`, { method: 'PATCH', body: { status } })
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    const from = NIST_STATUSES.findIndex((s) => s.key === c.status)
    const to = NIST_STATUSES.findIndex((s) => s.key === status)
    if (to !== from + 1) throw new ValidationError(`Vanaf "${nistLabel(c.status)}" kan de case alleen naar "${NIST_STATUSES[from + 1]?.label}".`)
    if (to >= 1) {
      const missing = [!c.classification && 'classificatie', !c.impact && 'businessimpact'].filter(Boolean)
      if (missing.length) throw new ValidationError(`Vul eerst ${missing.join(' en ')} in voordat de case naar ${nistLabel(status)} gaat.`)
    }
    c.status = status
    if (status === 'Gesloten') c.closedAt = new Date().toISOString()
    addEntry(db, c, 'StatusChange', `Status gewijzigd naar ${nistLabel(status)}.`, user, { isInternal: false })
  })
  emit(EVENTS.CaseUpdated, { caseId: id, status })
}

// US-18: notitie (intern, niet verwijderbaar)
export async function addNote(id, text) {
  const content = text?.trim()

  if (!content) throw new ValidationError('Schrijf eerst een notitie.')
  if (content.length > 5000) {
    throw new ValidationError('Een notitie mag maximaal 5000 tekens bevatten.')
  }

  if (isLive) {
    assertEmployee()
    const entry = await http(`/api/cases/${id}/notes`, {
      method: 'POST',
      body: { content },
    })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return entry
  }

  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    addEntry(db, c, 'Note', content, user)
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// US-27 + US-16: bericht van het SOC aan de klant; het eerste stopt de SLA-timer
// US-26: bericht van de klant aan het SOC
// POST /api/cases/{id}/messages (Nuseema, US-14): de eerste SOC-reactie stopt de SLA
export async function sendMessage(id, text) {
  if (!text?.trim()) throw new ValidationError('Schrijf eerst een bericht.')
  if (isLive) {
    const result = await http(`/api/cases/${id}/messages`, { method: 'POST', body: { content: text.trim() } })
    return { ...result, stoppedSla: result.slaStopped }
  }
  await delay()
  const user = currentUser()
  const fromClient = user.role === 'Client'
  const db = getDb()
  assertVisible(db.cases.find((x) => x.id === id))
  const stoppedSla = mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    addEntry(db, c, 'Message', text.trim(), user, { isInternal: false, direction: fromClient ? 'fromClient' : 'toClient' })
    if (!fromClient && !c.firstResponseAt) {
      c.firstResponseAt = new Date().toISOString()
      c.slaMet = new Date(c.firstResponseAt) <= new Date(c.slaDeadlineAt)
      return true
    }
    return false
  })
  const c = db.cases.find((x) => x.id === id)
  emit(EVENTS.MessageReceived, { caseId: id, fromClient, assignedToUserId: c.assignedToUserId, tenantId: c.tenantId })
  return { stoppedSla, slaStopped: stoppedSla }
}

// US-19: stap afvinken
export async function completeStep(id, stepId) {
  if (isLive) {
    await http(`/api/cases/${id}/playbook/${stepId}`, { method: 'POST', body: { skip: false } })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return
  }
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    if (c.status === 'Gesloten') throw new ConflictError('Deze case is gesloten.')
    const step = c.playbook.steps.find((s) => s.id === stepId)
    if (!step) throw new NotFoundError()
    if (step.status !== 'open') throw new ConflictError('Deze stap is al verwerkt.')
    const def = (PLAYBOOKS[c.playbook.key] ?? PLAYBOOKS.overig).steps.find((s) => s.id === stepId)
    Object.assign(step, { status: 'done', by: user.name, at: new Date().toISOString() })
    addEntry(db, c, 'PlaybookStep', `Playbookstap afgerond: ${def.title}.`, user)
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// US-20: stap overslaan alleen met reden van minimaal 10 tekens
export async function skipStep(id, stepId, reason) {
  if (isLive) {
    await http(`/api/cases/${id}/playbook/${stepId}`, { method: 'POST', body: { skip: true, reason } })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return
  }
  await delay()
  const user = assertEmployee()
  if (!reason || reason.trim().length < 10) throw new ValidationError('Geef een reden van minimaal 10 tekens om deze stap over te slaan.')
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    if (!c) throw new NotFoundError()
    if (c.status === 'Gesloten') throw new ConflictError('Deze case is gesloten.')
    const step = c.playbook.steps.find((s) => s.id === stepId)
    if (!step) throw new NotFoundError()
    if (step.status !== 'open') throw new ConflictError('Deze stap is al verwerkt.')
    const def = (PLAYBOOKS[c.playbook.key] ?? PLAYBOOKS.overig).steps.find((s) => s.id === stepId)
    Object.assign(step, { status: 'skipped', by: user.name, at: new Date().toISOString(), reason: reason.trim() })
    addEntry(db, c, 'PlaybookStep', `Playbookstap overgeslagen: ${def.title}. Reden: ${reason.trim()}`, user)
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// US-21: alleen PDF tot 25 MB
export async function uploadFile(id, file) {
  const user = assertEmployee()
  if (file.size > MAX_FILE) throw new ValidationError(`"${file.name}" is groter dan 25 MB.`)
  if (!file.name.toLowerCase().endsWith('.pdf') || await file.slice(0, 5).text() !== '%PDF-') {
    throw new ValidationError(`"${file.name}" is geen PDF. Alleen PDF-bestanden worden geaccepteerd.`)
  }
  if (isLive) {
    const body = new FormData()
    body.append('file', file)
    await http(`/api/cases/${id}/files`, { method: 'POST', body })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return
  }
  await delay(200)
  if (!getDb().cases.some((c) => c.id === id)) throw new NotFoundError()
  const blobKey = crypto.randomUUID()
  await accessCaseFile('readwrite', (store) => store.add(file, blobKey))
  try {
    mutate((db) => {
      const c = db.cases.find((x) => x.id === id)
      if (!c) throw new NotFoundError()
      c.files.push({
        id: nextId('file'), tenantId: c.tenantId, blobKey, name: file.name,
        size: file.size, isFinalReport: false, uploadedAt: new Date().toISOString(), uploadedBy: user.name,
      })
      addEntry(db, c, 'Other', `Bestand toegevoegd: ${file.name}.`, user)
    })
  } catch (error) {
    await accessCaseFile('readwrite', (store) => store.delete(blobKey))
    throw error
  }
  emit(EVENTS.CaseUpdated, { caseId: id })
}

export async function setFinalReport(id, fileId) {
  if (isLive) {
    await http(`/api/cases/${id}/files/${fileId}/final-report`, { method: 'PUT' })
    emit(EVENTS.CaseUpdated, { caseId: id })
    return
  }
  await delay()
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    const file = c?.files.find((f) => f.id === fileId)
    if (!file) throw new NotFoundError()
    for (const f of c.files) f.isFinalReport = f.id === fileId
    addEntry(db, c, 'Other', `Eindrapport gedeeld met de klant: ${file.name}.`, user)
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// Alleen voor de demo: zet een voorbeeld-eindrapport klaar en deel het met de klant
export async function addDemoFinalReport(id) {
  await delay(200)
  const user = assertEmployee()
  mutate((db) => {
    const c = db.cases.find((x) => x.id === id)
    for (const f of c.files) f.isFinalReport = false
    const name = `Eindrapport-case-${c.id}.pdf`
    c.files.push({ id: nextId('file'), tenantId: c.tenantId, name, size: 186_000, isFinalReport: true, uploadedAt: new Date().toISOString(), uploadedBy: user.name })
    addEntry(db, c, 'Other', `Eindrapport gedeeld met de klant: ${name}.`, user, { isInternal: false })
  })
  emit(EVENTS.CaseUpdated, { caseId: id })
}

// Download: klant krijgt alleen het eindrapport van de eigen case (US-29), anders 404
export async function downloadFile(caseId, fileId, name) {
  if (isLive) {
    const blob = await http(`/api/cases/${caseId}/files/${fileId}`, { asBlob: true })
    savePdf(blob, name)
    return
  }
  const db = getDb()
  const c = assertVisible(db.cases.find((x) => x.id === caseId))
  const f = c.files.find((x) => x.id === fileId)
  if (!f || (currentUser().role === 'Client' && !f.isFinalReport)) throw new NotFoundError()
  const blob = f.blobKey ? await accessCaseFile('readonly', (store) => store.get(f.blobKey)) : demoPdf(c, f)
  if (!blob) throw new NotFoundError()
  savePdf(blob, f.name)
}

function savePdf(blob, name) {
  const url = URL.createObjectURL(blob)
  const a = document.createElement('a')
  a.href = url
  a.download = name
  a.click()
  setTimeout(() => URL.revokeObjectURL(url), 2000)
}

// Een minimale, geldige PDF zodat de download in de demo echt opent
function demoPdf(c, f) {
  const lines = [`Eindrapport case #${c.id}`, c.title, `Classificatie: ${c.classification || '-'}`, `Impact: ${c.impact || '-'}`, `Bestand: ${f.name}`]
  const esc = (s) => s.normalize('NFD').replace(/[^\x20-\x7e]/g, '').replace(/([()\\])/g, '\\$1')
  const text = lines.map((l, i) => `BT /F1 ${i === 0 ? 18 : 12} Tf 72 ${740 - i * 24} Td (${esc(l)}) Tj ET`).join('\n')
  const objs = [
    '<< /Type /Catalog /Pages 2 0 R >>',
    '<< /Type /Pages /Kids [3 0 R] /Count 1 >>',
    '<< /Type /Page /Parent 2 0 R /MediaBox [0 0 612 792] /Contents 4 0 R /Resources << /Font << /F1 5 0 R >> >> >>',
    `<< /Length ${text.length} >>\nstream\n${text}\nendstream`,
    '<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>',
  ]
  let pdf = '%PDF-1.4\n'
  const offsets = []
  objs.forEach((o, i) => {
    offsets.push(pdf.length)
    pdf += `${i + 1} 0 obj\n${o}\nendobj\n`
  })
  const xref = pdf.length
  pdf += `xref\n0 ${objs.length + 1}\n0000000000 65535 f \n${offsets.map((o) => `${String(o).padStart(10, '0')} 00000 n \n`).join('')}`
  pdf += `trailer\n<< /Size ${objs.length + 1} /Root 1 0 R >>\nstartxref\n${xref}\n%%EOF`
  return new Blob([pdf], { type: 'application/pdf' })
}

// US-24 AC 3: naam van de eigen klant voor de kop van het portaal
export async function getMyTenant() {
  if (isLive) {
    const tenant = await http('/api/portal/tenant')
    return { ...tenant, initials: tenant.name.slice(0, 1).toUpperCase(), color: '#2F6FDB' }
  }
  const tenant = getDb().tenants.find((t) => t.id === currentUser().tenantId)
  if (!tenant) throw new NotFoundError()
  return clone({ id: tenant.id, name: tenant.name, initials: tenant.initials, color: tenant.color })
}

// US-24: cases van de eigen klant (klantportaal)
export async function listMyCases() {
  if (isLive) return http('/api/portal/cases')
  await delay()
  const db = getDb()
  return clone(
    scoped(db.cases)
      .filter((c) => !c.historical)
      .map((c) => ({ id: c.id, title: c.title, status: c.status, classification: c.classification, impact: c.impact, createdAt: c.createdAt, closedAt: c.closedAt, hasFinalReport: c.files.some((f) => f.isFinalReport) }))
      .sort((a, b) => new Date(b.createdAt) - new Date(a.createdAt)),
  )
}

// US-25: wat de klant van een case mag zien
export async function getMyCase(id) {
  if (isLive) return http(`/api/portal/cases/${id}`)
  await delay()
  const db = getDb()
  const c = assertVisible(db.cases.find((x) => x.id === id))
  return clone({
    id: c.id, title: c.title, description: c.description, status: c.status, triage: c.triage,
    classification: c.classification, impact: c.impact, createdAt: c.createdAt, closedAt: c.closedAt,
    finalReport: c.files.find((f) => f.isFinalReport) ?? null,
  })
}
