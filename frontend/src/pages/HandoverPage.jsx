// Overdrachtsrapport: US-22 (opstellen) en US-23 (inzien bij start dienst)
import { useState } from 'react'
import { Link } from 'react-router'
import { getShiftOverview, addHandoverItem, listReports } from '../api/handover'
import { EVENTS } from '../api/realtime'
import { useQuery, useAction } from '../lib/hooks'
import { HANDOVER_CATEGORIES, formatDate, formatTime, formatDateTime } from '../lib/format'
import { ErrorBox, Loading, Empty } from '../components/ui'

// Zet een ISO-datumstring om naar YYYY-MM-DD in de lokale tijdzone voor <input type="date">
function toLocalDateInputValue(isoString) {
  if (!isoString) return ''
  const d = new Date(isoString)
  if (Number.isNaN(d.getTime())) return ''
  const year = d.getFullYear()
  const month = String(d.getMonth() + 1).padStart(2, '0')
  const day = String(d.getDate()).padStart(2, '0')
  return `${year}-${month}-${day}`
}

// Rendert de lijst met overdrachtspunten van een rapport
function ReportItems({ report, tenants = [] }) {
  const items = report?.items || []
  if (!items.length && !report?.content) {
    return <Empty title="Nog geen punten">Voeg toe wat de volgende ploeg moet weten.</Empty>
  }

  return (
    <>
      {report.content && <p>{report.content}</p>}
      <ul className="timeline">
        {items.map((i) => {
          // Fallback voorkomen crashes als een categorie ontbreekt of niet in HANDOVER_CATEGORIES staat
          const categoryLabel = HANDOVER_CATEGORIES[i.category] || i.category || 'Overig'
          // Ondersteun zowel linkedCaseIds als caseIds afhankelijk van de API-respons
          const linkedCases = i.linkedCaseIds || i.caseIds || []
          const clientName = tenants.find((t) => t.id === i.clientId)?.name

          return (
            <li key={i.id} className="tl-item">
              <span className="tl-icon" aria-hidden="true">{categoryLabel[0]}</span>
              <div>
                <div className="tl-meta">
                  {/* Toont categorie, auteur en tijdstip van het overdrachtspunt */}
                  <b style={{ color: 'var(--text)' }}>{categoryLabel}</b> door {i.author || 'Onbekend'}, {formatDateTime(i.createdAt)}
                  {clientName && <span className="tag">{clientName}</span>}
                </div>
                <div className="tl-content">{i.text}</div>
                {linkedCases.length > 0 && (
                  <div className="row small" style={{ marginTop: 4 }}>
                    Cases: {linkedCases.map((id) => <Link key={id} to={`/cases/${id}`}>#{id}</Link>)}
                  </div>
                )}
              </div>
            </li>
          )
        })}
      </ul>
    </>
  )
}

// Formulier om een nieuw punt toe te voegen aan het actieve shift-rapport
function AddItemForm({ report, overview }) {
  const empty = { category: 'Other', text: '', clientId: '', linkedCaseIds: [] }
  const [form, setForm] = useState(empty)
  const action = useAction()

  const suggestedCases = overview?.suggestedOpenCases || []
  const tenants = overview?.tenants || []

  // Voegt een case-id toe aan de selectie of verwijdert deze bij opnieuw klikken
  const toggleCase = (id) =>
    setForm((f) => ({
      ...f,
      linkedCaseIds: f.linkedCaseIds.includes(id)
        ? f.linkedCaseIds.filter((x) => x !== id)
        : [...f.linkedCaseIds, id],
    }))

  return (
    <form
      className="stack"
      style={{ gap: 12 }}
      onSubmit={async (e) => {
        e.preventDefault()
        if (!report?.id) return
        const ok = await action.run(async () => {
          // Converteer lege clientId naar null en trim de overdrachtstekst
          await addHandoverItem(report.id, {
            ...form,
            text: form.text.trim(),
            clientId: form.clientId ? Number(form.clientId) : null,
          })
          return true
        })
        if (ok) setForm(empty)
      }}
    >
      <div className="grid-2">
        <div className="field">
          <label htmlFor="cat">Categorie</label>
          <select
            id="cat"
            className="select"
            value={form.category}
            onChange={(e) => setForm({ ...form, category: e.target.value })}
          >
            {Object.entries(HANDOVER_CATEGORIES).map(([k, v]) => (
              <option key={k} value={k}>{v}</option>
            ))}
          </select>
        </div>
        <div className="field">
          <label htmlFor="client">Klant (optioneel)</label>
          <select
            id="client"
            className="select"
            value={form.clientId}
            onChange={(e) => setForm({ ...form, clientId: e.target.value })}
          >
            <option value="">Geen specifieke klant</option>
            {tenants.map((t) => (
              <option key={t.id} value={t.id}>{t.name}</option>
            ))}
          </select>
        </div>
      </div>

      <div className="field">
        <label htmlFor="text">Wat moet de volgende ploeg weten?</label>
        <textarea
          id="text"
          className="textarea"
          value={form.text}
          onChange={(e) => setForm({ ...form, text: e.target.value })}
        />
      </div>

      {/* Voorgestelde open cases die de analist direct aan het overdrachtspunt kan koppelen */}
      <fieldset className="field" style={{ border: 0, padding: 0, margin: 0 }}>
        <legend style={{ fontWeight: 500, fontSize: '0.9rem', marginBottom: 6 }}>
          Open cases van deze shift koppelen
        </legend>
        <div className="stack" style={{ gap: 4, maxHeight: 160, overflowY: 'auto' }}>
          {suggestedCases.map((c) => (
            <label key={c.id} className="row small" style={{ gap: 8 }}>
              <input
                type="checkbox"
                checked={form.linkedCaseIds.includes(c.id)}
                onChange={() => toggleCase(c.id)}
              />
              #{c.id} {c.title} <span className="muted">({c.tenantName})</span>
            </label>
          ))}
        </div>
      </fieldset>

      <ErrorBox error={action.error} />
      <div>
        <button className="btn primary" disabled={action.pending || !form.text.trim() || !report?.id}>
          Toevoegen aan rapport
        </button>
      </div>
    </form>
  )
}

// Hoofdpagina voor de shift-overdracht: huidige dienst, vorige dienst en archief
export default function HandoverPage() {
  // Luistert naar HandoverUpdated-events zodat wijzigingen automatisch verversen
  const overview = useQuery(() => getShiftOverview(), [], { events: [EVENTS.HandoverUpdated] })
  const all = useQuery(() => listReports(), [], { events: [EVENTS.HandoverUpdated] })
  const [date, setDate] = useState('')

  if (!overview.data) {
    return overview.error ? <ErrorBox error={overview.error} /> : <Loading />
  }

  const { current, previous, tenants = [] } = overview.data

  // Sluit huidige en vorige dienst uit bij het samenstellen van oudere rapporten
  const others = (all.data || []).filter((r) => r.id !== current?.id && r.id !== previous?.id)
  const archive = date
    ? others.filter(
        (r) => toLocalDateInputValue(r.startsAt) === date || toLocalDateInputValue(r.endsAt) === date
      )
    : others

  return (
    <div className="stack">
      <div className="page-head">
        <div>
          <h1>Overdracht</h1>
        </div>
      </div>

      <div className="grid-2">
        {/* Linkerkolom: actieve dienst waar items worden toegevoegd */}
        <section className="panel">
          <div className="panel-head">
            <div>
              <h2>Jouw dienst{current?.shift ? `: ${current.shift.toLowerCase()}` : ''}</h2>
              {current && (
                <p className="small muted">
                  {formatDate(current.startsAt)}, {formatTime(current.startsAt)}–{formatTime(current.endsAt)}
                </p>
              )}
            </div>
          </div>
          <div className="panel-body stack">
            {current ? (
              <>
                <AddItemForm report={current} overview={overview.data} />
                <ReportItems report={current} tenants={tenants} />
              </>
            ) : (
              <Empty title="Geen actieve shift">Er is momenteel geen actief overdrachtsrapport.</Empty>
            )}
          </div>
        </section>

        {/* Rechterkolom: rapport van de vorige dienst voor snelle overdracht */}
        <section className="panel">
          <div className="panel-head">
            <div>
              <h2>Vorige dienst{previous?.shift ? `: ${previous.shift.toLowerCase()}` : ''}</h2>
              {previous && (
                <p className="small muted">
                  {formatDate(previous.startsAt)}, {formatTime(previous.startsAt)}–{formatTime(previous.endsAt)}
                </p>
              )}
            </div>
          </div>
          <div className="panel-body">
            {previous ? <ReportItems report={previous} tenants={tenants} /> : <Empty title="Geen vorig rapport" />}
          </div>
        </section>
      </div>

      {/* Archief van eerdere rapporten met datumfilter */}
      <section className="panel">
        <div className="panel-head">
          <h2>Oudere rapporten</h2>
          <div className="row">
            <label htmlFor="date" className="small">Zoek op datum</label>
            <input
              id="date"
              type="date"
              className="input"
              style={{ width: 'auto' }}
              value={date}
              onChange={(e) => setDate(e.target.value)}
            />
            {date && <button className="btn sm ghost" onClick={() => setDate('')}>Wissen</button>}
          </div>
        </div>
        <div className="panel-body stack">
          {all.error ? <ErrorBox error={all.error} /> : all.loading ? <Loading /> : archive.length === 0 ? (
            <p className="muted">Geen rapporten gevonden{date ? ' op deze datum' : ''}.</p>
          ) : (
            archive.map((r) => (
              <div key={r.id}>
                <h3 style={{ marginBottom: 4 }}>{r.shift}, {formatDate(r.startsAt)}</h3>
                <ReportItems report={r} tenants={tenants} />
              </div>
            ))
          )}
        </div>
      </section>
    </div>
  )
}
