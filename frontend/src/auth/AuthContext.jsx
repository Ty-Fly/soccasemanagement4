import { createContext, useCallback, useContext, useEffect, useMemo, useState } from 'react'
import { clearSession, getSession, saveSession } from './session'
import { startRealtime, stopRealtime } from '../api/realtime'
import { isLive } from '../config'

const AuthContext = createContext(null)

export function AuthProvider({ children }) {
  const [user, setUser] = useState(() => {
    const session = getSession()
    return isLive && !session?.token ? null : session
  })

  const signIn = useCallback((session) => {
    saveSession(session)
    setUser(session)
  }, [])

  const signOut = useCallback(() => {
    clearSession()
    setUser(null)
  }, [])

  // US-06: realtime verbinding zolang er iemand is ingelogd (alleen live-modus)
  useEffect(() => {
    if (!user?.token) return
    startRealtime()
    return () => { stopRealtime() }
  }, [user?.token])

  const value = useMemo(() => ({ user, signIn, signOut }), [user, signIn, signOut])
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  return useContext(AuthContext)
}
