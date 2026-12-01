
import { HubConnectionBuilder, LogLevel } from '@microsoft/signalr'
import { isLive } from '../config'
import { getSession } from '../auth/session'

// Realtime-laag. Eventnamen zijn gelijk aan backend/Hubs/SocHubEvents.cs,
// zodat dit later 1-op-1 op SignalR (@microsoft/signalr, /hubs/soc) kan.
//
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

// ... bestaande code (channel, dispatch, emit, subscribe) blijft gelijk ...

// ===== US-06: echte realtime-verbinding met de backend (alleen in live-modus) =====
let connection = null

export async function startRealtime() {
  if (!isLive || connection) return

  const c = new HubConnectionBuilder()
    .withUrl('/hubs/soc', { accessTokenFactory: () => getSession()?.token ?? '' })
    .withAutomaticReconnect() // probeert na 0, 2, 10 en 30 sec opnieuw
    .configureLogging(LogLevel.Warning)
    .build()
  connection = c

  // Elk backend-event doorgeven aan dezelfde listeners als in mock-modus.
  // remote = true: het komt van buiten deze tab (nodig voor de toasts).
  for (const name of Object.values(EVENTS)) {
    c.on(name, (payload) => dispatch(name, payload, true))
  }
  c.onreconnected(() => dispatch(EVENTS.Reconnected, {}, true))

  try {
    await c.start()
  } catch (err) {
    // Alleen opruimen als dit nog de actieve verbinding is (React StrictMode start/stopt dubbel)
    if (connection === c) {
      console.warn('[realtime] verbinden mislukt', err)
      connection = null
    }
  }
}

export async function stopRealtime() {
  const c = connection
  connection = null
  await c?.stop()
}
