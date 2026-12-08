
import {
  HubConnectionBuilder,
  LogLevel,
} from '@microsoft/signalr'

import { isLive } from "../config.js";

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
  SlaStopped: 'SlaStopped',
}

const listeners = new Set()

// BroadcastChannel wordt alleen gebruikt voor de mockmodus.
const channel =
  !isLive && typeof BroadcastChannel !== 'undefined'
    ? new BroadcastChannel('soc-realtime')
    : null

channel?.addEventListener('message', (event) => {
  const { name, payload } = event.data ?? {}

  if (name) {
    dispatch(name, payload, true)
  }
})

function dispatch(name, payload = {}, remote = false) {
  listeners.forEach((listener) => {
    try {
      listener(name, payload, remote)
    } catch (error) {
      console.error('Realtime listener error:', error)
    }
  })
}

export function emit(name, payload = {}) {
  dispatch(name, payload, false)

  if (!isLive) {
    channel?.postMessage({ name, payload })
  }
}

export function subscribe(listener) {
  listeners.add(listener)

  return () => {
    listeners.delete(listener)
  }
}

export async function startRealtime(token) {
  if (!isLive || !token) {
    return () => {}
  }

  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/soc', {
      accessTokenFactory: () => token,
    })
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Information)
    .build()

  // Registreer alle bekende events.
  Object.values(EVENTS).forEach((eventName) => {
    connection.on(eventName, (payload) => {
      dispatch(eventName, payload ?? {}, true)
    })
  })

  connection.onreconnecting((error) => {
    console.warn('SignalR verbinding wordt opnieuw gemaakt:', error)
  })

  connection.onreconnected((connectionId) => {
    console.info('SignalR opnieuw verbonden:', connectionId)
  })

  connection.onclose((error) => {
    if (error) {
      console.error('SignalR verbinding gesloten:', error)
    }
  })

  let cancelled = false

  // Probeer ook opnieuw te verbinden als de eerste start mislukt.
  const connect = async () => {
    while (!cancelled) {
      try {
        await connection.start()
        console.info('SignalR verbonden met de backend')
        return
      } catch (error) {
        console.error('SignalR verbinden mislukt:', error)

        if (!cancelled) {
          await new Promise((resolve) => setTimeout(resolve, 5000))
        }
      }
    }
  }

  void connect()

  // Deze functie wordt uitgevoerd wanneer de gebruiker uitlogt
  // of wanneer de AuthProvider wordt opgeruimd.
  return () => {
    cancelled = true
    void connection.stop()
  }
}
