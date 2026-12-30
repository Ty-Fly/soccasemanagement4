import { useCallback, useEffect, useRef, useState } from 'react'
import { subscribe } from '../api/realtime'

// Haalt data op en haalt opnieuw op bij een realtime-event of polling-interval (< 5 sec).
// `events`: lijst eventnamen waarop ververst wordt; leeg = op alle events.
// `pollMs`: optioneel interval in ms (bijv. 3500 voor US-25 / US-26).
export function useQuery(fetcher, deps = [], { events = [], pollMs = 0 } = {}) {
  const [state, setState] = useState({ data: null, error: null, loading: true })
  const fetcherRef = useRef(fetcher)
  fetcherRef.current = fetcher

  const load = useCallback(async ({ silent = false } = {}) => {
    if (!silent) {
      setState((s) => ({ ...s, loading: true }))
    }
    try {
      const data = await fetcherRef.current()
      setState({ data, error: null, loading: false })
    } catch (error) {
      // Een mislukte achtergrondverversing laat het scherm (en getypte tekst) staan
      setState((s) => (silent && s.data ? { ...s, loading: false } : { data: s.data, error, loading: false }))
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps)

  useEffect(() => {
    load({ silent: false })
  }, [load])

  const eventKey = events.join(',')
  useEffect(
    () =>
      subscribe((name) => {
        if (!eventKey || eventKey.split(',').includes(name)) {
          load({ silent: true })
        }
      }),
    [load, eventKey],
  )

  useEffect(() => {
    if (!pollMs || pollMs <= 0) return
    const tick = () => {
      if (document.visibilityState === 'visible') {
        load({ silent: true })
      }
    }
    const timer = setInterval(tick, pollMs)
    document.addEventListener('visibilitychange', tick)
    return () => {
      clearInterval(timer)
      document.removeEventListener('visibilitychange', tick)
    }
  }, [load, pollMs])

  return { ...state, reload: () => load({ silent: true }) }
}

// Tikt iedere seconde, voor live SLA-timers
export function useNow(interval = 1000) {
  const [now, setNow] = useState(() => Date.now())
  useEffect(() => {
    const t = setInterval(() => setNow(Date.now()), interval)
    return () => clearInterval(t)
  }, [interval])
  return now
}

// Voert een actie uit met laad- en foutstatus
export function useAction() {
  const [pending, setPending] = useState(false)
  const [error, setError] = useState(null)
  const run = useCallback(async (fn) => {
    setPending(true)
    setError(null)
    try {
      return await fn()
    } catch (e) {
      setError(e.message || 'Er ging iets mis.')
      return undefined
    } finally {
      setPending(false)
    }
  }, [])
  return { pending, error, setError, run }
}
