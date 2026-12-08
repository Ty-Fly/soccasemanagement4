
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useMemo,
  useState,
} from 'react'
import { clearSession, getSession, saveSession } from './session'
import { startRealtime } from '../api/realtime'

const AuthContext = createContext(null)

export function AuthProvider({ children }) {
  const [user, setUser] = useState(() => getSession())

  const signIn = useCallback((session) => {
    saveSession(session)
    setUser(session)
  }, [])

  const signOut = useCallback(() => {
    clearSession()
    setUser(null)
  }, [])

  useEffect(() => {
    return startRealtime(user?.token)
  }, [user?.token])

  const value = useMemo(
    () => ({ user, signIn, signOut }),
    [user, signIn, signOut],
  )

  return (
    <AuthContext.Provider value={value}>
      {children}
    </AuthContext.Provider>
  )
}

// eslint-disable-next-line react-refresh/only-export-components
export function useAuth() {
  return useContext(AuthContext)
}
