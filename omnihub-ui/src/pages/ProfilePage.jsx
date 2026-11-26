import { useEffect, useState } from 'react';
import { Save } from 'lucide-react';
import { api } from '../api';
import { getIdKey, prettyKey } from '../utils';
import { Field, fromInputValue, inferType, toInputValue } from '../components/FormFields';
import { useToast } from '../components/Toast';

export default function ProfilePage({ mod }) {
  const toast = useToast();
  const [data, setData] = useState(null);
  const [vals, setVals] = useState({});
  const [err, setErr] = useState(null);

  useEffect(() => {
    api(mod.endpoint)
      .then((d) => {
        const obj = Array.isArray(d) ? d[0] : d;
        setData(obj || {});
        const v = {};
        Object.entries(obj || {}).forEach(([k, val]) => { v[k] = toInputValue(inferType(k, val), val); });
        setVals(v);
      })
      .catch(setErr);
  }, [mod.endpoint]);

  const keys = Object.keys(data || {}).filter((k) => k !== getIdKey(data) && !/password|hash|salt/i.test(k));

  async function save(e) {
    e.preventDefault();
    const body = { ...data };
    keys.forEach((k) => { body[k] = fromInputValue(inferType(k, data[k]), vals[k]); });
    try { await api(mod.endpoint, { method: 'PUT', body }); toast('success', 'Profile updated'); }
    catch (er) { toast('error', er.message); }
  }

  return (
    <div className="stack">
      <div className="page-head">
        <div className="head-icon"><mod.icon size={22} /></div>
        <div><h1>{mod.title}</h1><p>{mod.desc}</p></div>
      </div>
      {err && <div className="card error-card"><b>{err.message}</b><p>Request: <code>GET {mod.endpoint}</code></p></div>}
      {!data && !err && <div className="card"><div className="skeleton tall" /></div>}
      {data && (
        <form className="card profile" onSubmit={save}>
          <div className="profile-hero">
            <div className="avatar big">{String(vals[keys[0]] || '?').slice(0, 1).toUpperCase()}</div>
            <div><b>{vals[keys.find((k) => /name/i.test(k))] || 'Your account'}</b><small>{keys.length} fields on file</small></div>
          </div>
          <div className="grid2">
            {keys.map((k) => (
              <Field key={k} name={k} type={inferType(k, data[k])} value={vals[k]} onChange={(v) => setVals({ ...vals, [k]: v })} />
            ))}
          </div>
          <button className="btn primary"><Save size={16} /> Save profile</button>
        </form>
      )}
    </div>
  );
}