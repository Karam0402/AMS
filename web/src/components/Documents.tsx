import { useRef, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { api, download, upload } from '../api/client';
import { localTime } from '../api/platform';
import { ErrorAlert } from './ui';

export interface DocumentInfo {
  publicId: string;
  fileName: string;
  contentType: string;
  sizeBytes: number;
  category: string;
  uploadedByName?: string | null;
  uploadedAt: string;
}

const CATEGORIES = ['Document', 'Image', 'Invoice', 'Warranty', 'Evidence', 'Other'];
const ACCEPT = '.pdf,.png,.jpg,.jpeg,.gif,.webp,.txt,.csv,.docx,.xlsx,.pptx';
const MAX_BYTES = 20 * 1024 * 1024;

export function fileSize(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(0)} KB`;
  return `${(bytes / 1024 / 1024).toFixed(1)} MB`;
}

/** Attachments of one record. `basePath` is the record route, for example /asset/assets/AST-2026-00001. */
export function DocumentsPanel({ basePath, canManage, defaultCategory = 'Document' }: { basePath: string; canManage: boolean; defaultCategory?: string }) {
  const queryClient = useQueryClient();
  const input = useRef<HTMLInputElement>(null);
  const [category, setCategory] = useState(defaultCategory);
  const [tooBig, setTooBig] = useState<string | null>(null);
  const key = ['documents', basePath];
  const docs = useQuery({ queryKey: key, queryFn: () => api.get<DocumentInfo[]>(`${basePath}/documents`) });
  const add = useMutation({
    mutationFn: (file: File) => upload<DocumentInfo>(`${basePath}/documents`, file, { category }),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: key }),
  });
  const remove = useMutation({
    mutationFn: (id: string) => api.delete(`${basePath}/documents/${id}`),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: key }),
  });
  const get = useMutation({ mutationFn: (d: DocumentInfo) => download(`${basePath}/documents/${d.publicId}`, d.fileName) });

  function pick(files: FileList | null) {
    const file = files?.[0];
    if (input.current) input.current.value = '';
    if (!file) return;
    if (file.size > MAX_BYTES) {
      setTooBig(`${file.name} is ${fileSize(file.size)}. Files can be up to 20 MB.`);
      return;
    }
    setTooBig(null);
    add.mutate(file);
  }

  return (
    <div className="stack">
      <ErrorAlert error={docs.error ?? add.error ?? remove.error ?? get.error ?? (tooBig ? new Error(tooBig) : null)} />
      {canManage && (
        <div className="actions">
          <select className="select" aria-label="File category" value={category} onChange={(e) => setCategory(e.target.value)} style={{ width: 160 }}>
            {CATEGORIES.map((c) => <option key={c}>{c}</option>)}
          </select>
          <input ref={input} type="file" accept={ACCEPT} hidden onChange={(e) => pick(e.target.files)} />
          <button type="button" className="btn" disabled={add.isPending} onClick={() => input.current?.click()}>{add.isPending ? 'Uploading…' : 'Attach a file'}</button>
          <span className="help" style={{ alignSelf: 'center' }}>PDF, images, Office files, text or CSV. Up to 20 MB.</span>
        </div>
      )}
      {docs.isLoading && <p className="help">Loading files…</p>}
      {docs.data?.length === 0 && <p className="help">No files attached yet.</p>}
      {!!docs.data?.length && (
        <div className="table-wrap">
          <table className="t">
            <thead><tr><th>File</th><th>Category</th><th>Size</th><th>Added</th><th aria-label="Actions" /></tr></thead>
            <tbody>
              {docs.data.map((d) => (
                <tr key={d.publicId}>
                  <td><button type="button" className="link" onClick={() => get.mutate(d)}>{d.fileName}</button></td>
                  <td>{d.category}</td>
                  <td>{fileSize(d.sizeBytes)}</td>
                  <td>{localTime(d.uploadedAt)}<div className="help">{d.uploadedByName}</div></td>
                  <td style={{ textAlign: 'right' }}>
                    {canManage && <button type="button" className="btn small danger" disabled={remove.isPending} onClick={() => { if (window.confirm(`Remove ${d.fileName}?`)) remove.mutate(d.publicId); }}>Remove</button>}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </div>
  );
}
