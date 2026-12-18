import { useQuery } from '@tanstack/react-query';
import { api } from './client';

/** The organisation's company logo. dataUrl is null when none is set. */
export interface CompanyLogo {
  dataUrl: string | null;
  fileName: string | null;
  contentType: string | null;
  sizeBytes: number;
  modifiedAt: string | null;
}

export const LOGO_TYPES = ['image/png', 'image/jpeg', 'image/svg+xml'];
export const LOGO_ACCEPT = '.png,.jpg,.jpeg,.svg,image/png,image/jpeg,image/svg+xml';
export const LOGO_MAX_BYTES = 512 * 1024;
export const companyLogoKey = ['company-logo'] as const;

export const getCompanyLogo = () => api.get<CompanyLogo>('/platform/settings/logo');
export const saveCompanyLogo = (logo: { fileName: string; contentType: string; content: string }) => api.put<CompanyLogo>('/platform/settings/logo', logo);
export const deleteCompanyLogo = () => api.delete<CompanyLogo>('/platform/settings/logo');

/** The logo for the top bar, labels and anything else that shows it. Cached for the session; settings refresh it on change. */
export function useCompanyLogo(enabled = true): string | null {
  const q = useQuery({ queryKey: companyLogoKey, queryFn: getCompanyLogo, staleTime: 15 * 60_000, enabled, retry: false });
  return q.data?.dataUrl ?? null;
}

/** The type of a chosen file, by its MIME type or, when the browser gives none, by its extension. */
export function logoType(file: File): string | null {
  if (LOGO_TYPES.includes(file.type)) return file.type;
  const ext = file.name.toLowerCase().split('.').pop();
  return ext === 'png' ? 'image/png' : ext === 'jpg' || ext === 'jpeg' ? 'image/jpeg' : ext === 'svg' ? 'image/svg+xml' : null;
}

export function readAsDataUrl(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result));
    reader.onerror = () => reject(reader.error ?? new Error('The file could not be read.'));
    reader.readAsDataURL(file);
  });
}
