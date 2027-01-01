// Inloggen via Kuray's endpoints (branch kuray/auth, US-02):
//   POST /api/register         { email, password }        -> 202 { secret, provisioningUri }
//   POST /api/register/verify  { email, password, code }  -> 204
//   POST /api/login            { email, password, code }  -> 200 { token }
// Demo-login gebruikt mockdata of een JWT van de development-backend.
import { http, ApiError, isBackendUnreachable } from './http'
import { sessionFromToken } from '../auth/session'
import { isLive } from '../config'
import { getDb } from './mock/db'

function friendly(error, context) {
  if (isBackendUnreachable(error)) {
    return 'De backend is niet bereikbaar. Start de API (dotnet run --launch-profile https) of log in met een demo-account.'
  }
  if (error instanceof ApiError) {
    if (error.status === 423) return 'Dit account is na 5 mislukte pogingen 15 minuten geblokkeerd. Probeer het later opnieuw.'
    if (error.status === 429) return 'Te veel pogingen. Wacht een minuut en probeer het opnieuw.'
    if (error.status === 400) return 'Controleer de invoer: een geldig e-mailadres en een code van 6 cijfers.'
    if (error.status === 409) return 'Tweestapsverificatie is voor dit account al ingesteld. Log gewoon in.'
    if (error.status === 401) {
      return context === 'login'
        ? 'E-mailadres, wachtwoord of code klopt niet. Nog geen 2FA ingesteld? Kies dan "Stel eerst tweestapsverificatie in".'
        : 'E-mailadres, wachtwoord of code klopt niet.'
    }
  }
  return error.message || 'Er ging iets mis.'
}

export async function login({ email, password, code }) {
  try {
    const { token } = await http('/api/login', { method: 'POST', auth: false, body: { email, password, code } })
    return sessionFromToken(token)
  } catch (error) {
    throw new Error(friendly(error, 'login'), { cause: error })
  }
}

export async function startTwoFactorSetup({ email, password }) {
  try {
    return await http('/api/register', { method: 'POST', auth: false, body: { email, password } })
  } catch (error) {
    throw new Error(friendly(error, 'register'), { cause: error })
  }
}

export async function confirmTwoFactorSetup({ email, password, code }) {
  try {
    await http('/api/register/verify', { method: 'POST', auth: false, body: { email, password, code } })
  } catch (error) {
    throw new Error(friendly(error, 'verify'), { cause: error })
  }
}

export async function setInvitationPassword({ token, password }) {
  try {
    return await http('/api/account-invitations/setup', {
      method: 'POST',
      auth: false,
      body: { token, password },
    })
  } catch (error) {
    if (error instanceof ApiError && error.status === 401) {
      throw new Error(
        'Deze setup-link is ongeldig, verlopen of al gebruikt. Vraag je manager om een nieuwe link.',
        { cause: error },
      )
    }
    throw new Error(error.message || 'Het wachtwoord kon niet worden ingesteld.', { cause: error })
  }
}

export function demoAccounts() {
  if (isLive && !import.meta.env.DEV) return []
  return getDb().users.filter((u) => u.active && [1, 3, 4, 5, 6, 7].includes(u.id))
}

export async function demoSession(userId) {
  const u = demoAccounts().find((account) => account.id === userId)
  if (!u) throw new Error('Dit demo-account is niet beschikbaar.')

  if (isLive) {
    try {
      const { token } = await http('/api/dev/token', {
        method: 'POST',
        auth: false,
        body: { email: u.email },
      })
      const session = sessionFromToken(token)
      return { ...session, email: session.email || u.email }
    } catch (error) {
      const message = error instanceof ApiError && error.status === 404
        ? 'Dit demo-account is niet beschikbaar. Controleer of de backend in Development draait en de demoaccounts aanwezig zijn.'
        : 'Demo-login mislukt. Controleer of de Development-backend bereikbaar is en probeer opnieuw.'
      throw new Error(message, { cause: error })
    }
  }

  return { token: null, source: 'demo', userId: u.id, tenantId: u.tenantId, role: u.role, email: u.email, name: u.name, expiresAt: null }
}
