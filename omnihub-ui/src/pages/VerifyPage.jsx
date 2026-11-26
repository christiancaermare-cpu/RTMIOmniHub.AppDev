import { useState } from 'react';
import { ScanLine, ShieldCheck, ShieldX } from 'lucide-react';
import { api } from '../api';
import { prettyKey } from '../utils';

export default function VerifyPage({ mod }) {
  const [ref, setRef] = useState('');
  const [res, setRes] = useState(null);
  const [busy, setBusy] = useState(false);

  async function check(e) {
    e.preventDefault();
    if (!ref.trim()) return;
    setBusy(true);
    try {
      const d = await api(`${mod.endpoint}/${encodeURIComponent(ref.trim())}`);
      const valid = typeof d === 'boolean' ? d : d?.isValid ?? d?.valid ?? !/(cancel|invalid|used|expired)/i.test(JSON.stringify(d));
      setRes({ valid, data: typeof d === 'object' ? d : null });
    } catch (er) {
      setRes({ valid: false, message: er.status === 404 ? 'No ticket found with that reference.' : er.message });
    } finally { setBusy(false); }
  }

  return (
    <div className="stack">
      <div className="page-head">
        <div className="head-icon"><mod.icon size={22} /></div>
        <div><h1>{mod.title}</h1><p>{mod.desc}</p></div>
      </div>
      <form className="card verify" onSubmit={check}>
        <ScanLine size={34} className="scan" />
        <input placeholder="Enter ticket reference…" value={ref} onChange={(e) => setRef(e.target.value)} autoFocus />
        <button className="btn primary" disabled={busy}>{busy ? 'Checking…' : 'Verify ticket'}</button>
      </form>
      {res && (
        <div className={'card result ' + (res.valid ? 'ok' : 'bad')}>
          {res.valid ? <ShieldCheck size={40} /> : <ShieldX size={40} />}
          <div>
            <h2>{res.valid ? 'Ticket is valid' : 'Ticket not valid'}</h2>
            {res.message && <p>{res.message}</p>}
            {res.data && (
              <dl>
                {Object.entries(res.data).filter(([, v]) => typeof v !== 'object').map(([k, v]) => (
                  <div key={k}><dt>{prettyKey(k)}</dt><dd>{String(v ?? '—')}</dd></div>
                ))}
              </dl>
            )}
          </div>
        </div>
      )}
    </div>
  );
}