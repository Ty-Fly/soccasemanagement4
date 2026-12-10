import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { isLive } from '../config'
import { getSession } from '../auth/session'

// Realtime-laag. Eventnamen zijn gelijk aan backend/Hubs/SocHubEvents.cs.
//
// Live-modus: SignalR-verbinding met /hubs/soc (zie startRealtime onderaan).
// In mock-modus gebruiken we een BroadcastChannel: wijzigingen in de ene tab
// (bijv. analist) komen binnen 5 sec in een andere tab (bijv. klantportaal).
export const EVENTS = {
  AlertReceived: 'AlertReceived',
  AlertClosed: 'AlertClosed',
  AlertPromoted: 'AlertPromoted',
  AlertLinked: 'AlertLinked',
  CaseCreated: 'CaseCreated',
  CaseClosed: 'CaseClosed',
  CaseAssigned: 'CaseAssigned',
  CaseUpdated: 'CaseUpdated',
  MessageReceived: 'MessageReceived',
  HandoverUpdated: 'HandoverUpdated',
  UsersChanged: 'UsersChanged',
  SlaStopped: 'SlaStopped', // US-14: eerste SOC-reactie stopt de SLA
  // Alleen frontend: na een herverbinding opnieuw laden (events tijdens de onderbreking zijn gemist)
  Reconnected: 'Reconnected',
}

const listeners = new Set()
const channel = typeof BroadcastChannel !== 'undefined' ? new BroadcastChannel('soc-realtime') : null

channel?.addEventListener('message', (e) => {
  const { name, payload } = e.data || {}
  dispatch(name, payload, true)
})

function dispatch(name, payload, remote) {
  for (const listener of listeners) listener(name, payload, remote)
}

export function emit(name, payload = {}) {
  dispatch(name, payload, false)
  channel?.postMessage({ name, payload })
}

// Luister naar alle events. Geeft een unsubscribe-functie terug.
export function subscribe(listener) {
  listeners.add(listener)
  return () => listeners.delete(listener)
}

// ===== US-06: echte realtime-verbinding met de backend (alleen in live-modus) =====

let connection = null

// Nooit opgeven: 0, 2 en 5 sec, daarna elke 10 sec opnieuw proberen.
// (De standaard van withAutomaticReconnect stopt na 4 pogingen, ongeveer 42 sec.)
const retryDelay = ({ previousRetryCount }) => [0, 2000, 5000][previousRetryCount] ?? 10_000

export async function startRealtime() {
  if (!isLive || connection) return

  const c = new HubConnectionBuilder()
    .withUrl('/hubs/soc', { accessTokenFactory: () => getSession()?.token ?? '' })
    .withAutomaticReconnect({ nextRetryDelayInMilliseconds: retryDelay })
    .configureLogging(LogLevel.Warning)
    .build()
  connection = c

  // Elk backend-event doorgeven aan dezelfde listeners als in mock-modus.
  // remote = true: het komt van buiten deze tab (nodig voor de toasts).
  for (const name of Object.values(EVENTS)) {
    c.on(name, (payload) => dispatch(name, payload, true))
  }
  c.onreconnected(() => dispatch(EVENTS.Reconnected, {}, true))

  await connect(c, 0)
}

// Eerste verbinding. withAutomaticReconnect geldt pas NA een geslaagde start,
// dus als de backend bij het laden nog niet bereikbaar is, proberen we het hier zelf opnieuw.
async function connect(c, attempt) {
  try {
    await c.start()
    // Lukte het pas na een mislukte poging? Dan kunnen er alerts gemist zijn: opnieuw laden.
    if (attempt > 0) dispatch(EVENTS.Reconnected, {}, true)
  } catch (err) {
    if (connection !== c) return // inmiddels gestopt (uitloggen of React StrictMode)
    console.warn('[realtime] verbinden mislukt, nieuwe poging volgt', err)
    setTimeout(() => { if (connection === c) connect(c, attempt + 1) }, retryDelay({ previousRetryCount: attempt + 1 }))
  }
}

export async function stopRealtime() {
  const c = connection
  connection = null
  await c?.stop()
}