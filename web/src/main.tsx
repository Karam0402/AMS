import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { App } from './App';
import { AuthProvider } from './auth/AuthContext';
import { QuickAddProvider } from './forms/QuickAdd';
import { ApiError } from './api/client';
import './i18n';
import { LanguageSync } from './i18n/LanguageSync';
// Fonts ship with the app, so it works on intranets with no internet access and needs no third-party requests.
import '@fontsource/inter/400.css';
import '@fontsource/inter/500.css';
import '@fontsource/inter/600.css';
import '@fontsource/space-grotesk/500.css';
import '@fontsource/space-grotesk/600.css';
import '@fontsource/space-grotesk/700.css';
import './styles.css';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      // Retry only failures that might pass next time: network errors and server errors.
      retry: (count, error) => count < 2 && (!(error instanceof ApiError) || error.status === 0 || error.status >= 500),
    },
  },
});

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <LanguageSync />
        <QuickAddProvider>
          <App />
        </QuickAddProvider>
      </AuthProvider>
    </QueryClientProvider>
  </StrictMode>,
);
