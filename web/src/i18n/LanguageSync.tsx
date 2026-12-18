import { useEffect } from 'react';
import { useAuth } from '../auth/AuthContext';
import { deviceLanguage, setDeviceLanguage, switchLanguage } from './index';

/** Keeps the screens in the signed-in user's language (user, then organisation, then English), or the device's before sign-in. */
export function LanguageSync() {
  const { status, user, preferences } = useAuth();
  const signedIn = status === 'signedIn';
  const language = signedIn ? preferences.languageCode : deviceLanguage();
  const scope = signedIn ? (user?.tenantCode ?? 'public') : 'public';
  useEffect(() => {
    if (status === 'loading') return;
    if (signedIn) setDeviceLanguage(language);
    void switchLanguage(language, scope);
  }, [status, signedIn, language, scope]);
  return null;
}
