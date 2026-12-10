import { useCallback, useEffect, useMemo, useState } from 'react';
import { ChevronLeft, ChevronRight, Pencil, Plus, RefreshCw, Search, Trash2, X, AlertTriangle, Inbox } from 'lucide-react';
import { api, ApiError } from '../api';
import { asList, getId, getIdKey, isIso, money, prettyKey, printTicket } from '../utils';
import { Field, fromInputValue, inferType, toInputValue } from '../components/FormFields';
import { useToast } from '../components/Toast';

const PAGE = 10;
const HIDDEN = /password|hash|salt/i;
const AUDIT_FIELD = /^(createdat|datecreated|postedat|issuedat|bookedat)$/i;
const OMIT_BUS_FIELD = /^$/; // nothing is hidden for buses any more (Bus Name and Seating Capacity are required)

// A column is an ID when its last word is "id": userId, roleId, "User ID", user_id, id ...
const isIdKey = (k) => prettyKey(String(k)).trim().split(' ').pop().toLowerCase() === 'id';

// Columns listed in `hide: [...]` in modules.js are removed from the table and the form
const isHidden = (mod, k) => mod?.hide?.some((h) => h.toLowerCase() === String(k).toLowerCase());

function Cell({ k, v }) {
  if (v == null || v === '') return <span className="dim">—</span>;

  // Category: job_hiring -> Job hiring
  if (/category/i.test(k)) {
    const text = String(v).replace(/_/g, ' ');
    return (
      <span className="badge s-info" style={{ whiteSpace: 'nowrap' }}>
        {text.charAt(0).toUpperCase() + text.slice(1)}
      </span>
    );
  }

  // Is published: true -> Yes, false -> No
  if (/published$/i.test(k)) {
    const yes = String(v).toLowerCase() === 'true';
    return (
      <span className={'badge ' + (yes ? 's-good' : 's-bad')} style={{ whiteSpace: 'nowrap' }}>
        {yes ? 'Yes' : 'No'}
      </span>
    );
  }

  if (typeof v === 'boolean') return <span className={'badge ' + (v ? 's-good' : 's-bad')}>{v ? 'Yes' : 'No'}</span>;
  if (typeof v === 'object') return <code className="code">{JSON.stringify(v)}</code>;

  // Dates: readable date and time
  if (isIso(v) || /createdAt$/i.test(k)) {
    return <span className="mono">{new Date(v).toLocaleString('en-PH', { dateStyle: 'medium', timeStyle: 'short' })}</span>;
  }

  // Status: scheduled -> Scheduled
  if (/status|state|type$/i.test(k)) {
    const s = String(v).toLowerCase();
    const tone = /(avail|valid|paid|confirm|complete|arriv|resolv|active|onduty|open)/.test(s) ? 's-good'
      : /(cancel|fail|inactive|refund|leave|maint)/.test(s) ? 's-bad' : 's-info';
    return <span className={'badge ' + tone} style={{ textTransform: 'capitalize' }}>{String(v)}</span>;
  }

  if (typeof v === 'number' && /(fare|amount|price|total)/i.test(k)) return <span className="mono">{money(v)}</span>;
  // Show duration as "1h 30m" in the table
  if (typeof v === 'number' && /duration.*minutes$/i.test(k)) return <span className="mono">{Math.floor(v / 60)}h {v % 60}m</span>;

  return <span>{String(v)}</span>;
}

export default function ModulePage({ mod }) {
  const toast = useToast();
  const [rows, setRows] = useState([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState(null);
  const [q, setQ] = useState('');
  const [page, setPage] = useState(0);
  const [drawer, setDrawer] = useState(null);
  const [confirm, setConfirm] = useState(null);

  const canCreate = mod?.create !== false;
  const canUpdate = mod?.update !== false;
  const canRemove = mod?.remove !== false;

  const load = useCallback(async () => {
    if (!mod?.endpoint) return;
    setLoading(true);
    setError(null);
    try {
      setRows(asList(await api(mod.endpoint)));
    } catch (e) {
      setError(e);
      setRows([]);
    } finally {
      setLoading(false);
    }
  }, [mod?.endpoint]);

  useEffect(() => { load(); }, [load]);

  const columns = useMemo(() => {
    const set = new Set();
    rows.slice(0, 25).forEach((r) => Object.keys(r || {}).forEach((k) => {
      if (HIDDEN.test(k)) return;
      if (isHidden(mod, k)) return;                            // hide columns listed in modules.js
      if (!mod?.showIds && isIdKey(k)) return;                 // hide ID columns
      if (mod?.key === 'buses' && OMIT_BUS_FIELD.test(k)) return;
      set.add(k);
    }));
    return [...set].slice(0, 9);
  }, [rows, mod?.key, mod?.showIds, mod?.hide]);

  const filtered = useMemo(() => {
    const s = q.trim().toLowerCase();
    if (!s) return rows;
    return rows.filter((r) => JSON.stringify(r).toLowerCase().includes(s));
  }, [rows, q]);
  const pages = Math.max(1, Math.ceil(filtered.length / PAGE));
  const view = filtered.slice(page * PAGE, page * PAGE + PAGE);
  useEffect(() => setPage(0), [q]);

  async function runAction(a, row) {
    const id = getId(row);
    if (a.print) return printTicket(row);
    try {
      await api(a.url(row, id), { method: a.method || 'POST', body: a.body ? a.body(row) : undefined });
      toast('success', `${a.label} — done`);
      load();
    } catch (e) { toast('error', e.message); }
  }

  // Shows the server's own message, e.g. "Account deleted." or
  // "This account has history ... so it was switched off instead of deleted."
  async function doDelete(row) {
    try {
      const res = await api(`${mod.endpoint}/${getId(row)}`, { method: 'DELETE' });
      toast('success', res?.message || 'Deleted');
      setConfirm(null);
      load();
    } catch (e) {
      toast('error', e.message);
      setConfirm(null);
    }
  }

  async function openNew() {
    if (mod.fields) return setDrawer({ mode: 'create' });
    try {
      const schema = await api(`${mod.endpoint}/schema`);
      setDrawer({ mode: 'create', schema: Array.isArray(schema) ? schema : undefined });
    } catch {
      setDrawer({ mode: 'create' });
    }
  }

  const hasActions = canUpdate || canRemove || mod?.actions?.length;
  const Icon = mod?.icon || Inbox;

  return (
    <div className="stack">
      <div className="page-head">
        <div className="head-icon"><Icon size={22} /></div>
        <div>
          <h1>{mod?.title || 'Module'}</h1>
          <p>{mod?.desc || ''}</p>
        </div>
      </div>

      <div className="toolbar">
        <label className="search">
          <Search size={16} />
          <input placeholder="Search anything…" value={q} onChange={(e) => setQ(e.target.value)} />
        </label>
        <button className="btn ghost" onClick={load}><RefreshCw size={16} className={loading ? 'spin' : ''} /> Refresh</button>
        {canCreate && (
          <button className="btn primary" onClick={openNew}>
            <Plus size={16} /> New
          </button>
        )}
      </div>

      {error && <ErrorCard error={error} mod={mod} onRetry={load} />}

      {!error && (
        <div className="card table-card">
          <div className="table-wrap">
            <table>
              <thead>
                <tr>
                  {columns.map((c) => <th key={c}>{prettyKey(c)}</th>)}
                  {hasActions && <th className="right">Actions</th>}
                </tr>
              </thead>
              <tbody>
                {loading && Array.from({ length: 5 }).map((_, i) => (
                  <tr key={i}>
                    <td colSpan={Math.max(columns.length, 4) + 1}><div className="skeleton" /></td>
                  </tr>
                ))}
                {!loading && view.map((r, i) => (
                  <tr key={getId(r) ?? i} style={{ animationDelay: `${i * 30}ms` }}>
                    {columns.map((c) => <td key={c}><Cell k={c} v={r[c]} /></td>)}
                    {hasActions && (
                      <td className="right">
                        <div className="row-actions">
                          {mod.actions?.map((a) => (
                            <button key={a.label} className={'chip ' + (a.tone || '')}
                              onClick={() => (a.confirm ? setConfirm({ action: a, row: r }) : runAction(a, r))}>
                              {a.label}
                            </button>
                          ))}
                          {canUpdate && <button className="icon-btn" title="Edit" onClick={() => setDrawer({ mode: 'edit', row: r })}><Pencil size={15} /></button>}
                          {canRemove && <button className="icon-btn danger" title="Delete" onClick={() => setConfirm({ del: true, row: r })}><Trash2 size={15} /></button>}
                        </div>
                      </td>
                    )}
                  </tr>
                ))}
              </tbody>
            </table>
            {!loading && filtered.length === 0 && (
              <div className="empty"><Inbox size={34} /><b>Nothing here yet</b><span>{q ? 'No results match your search.' : 'This list is empty.'}</span></div>
            )}
          </div>
          {filtered.length > PAGE && (
            <div className="pager">
              <span>{filtered.length} records</span>
              <div>
                <button className="icon-btn" disabled={page === 0} onClick={() => setPage(page - 1)}><ChevronLeft size={16} /></button>
                <b>{page + 1} / {pages}</b>
                <button className="icon-btn" disabled={page + 1 >= pages} onClick={() => setPage(page + 1)}><ChevronRight size={16} /></button>
              </div>
            </div>
          )}
        </div>
      )}

      {drawer && (
        <Drawer
          key={`${drawer.mode}-${getId(drawer.row) ?? 'new'}`}
          mod={mod}
          state={drawer}
          sample={rows[0]}
          onClose={() => setDrawer(null)}
          onSaved={() => { setDrawer(null); load(); }}
        />
      )}

      {confirm && (
        <div className="modal-wrap" onClick={() => setConfirm(null)}>
          <div className="modal" onClick={(e) => e.stopPropagation()}>
            <AlertTriangle size={26} />
            <h3>{confirm.del ? 'Delete this record?' : confirm.action.confirm}</h3>
            <p>{confirm.del ? 'This cannot be undone.' : 'Please confirm to continue.'}</p>
            <div className="modal-btns">
              <button className="btn ghost" onClick={() => setConfirm(null)}>Keep it</button>
              <button className="btn danger" onClick={() => { const c = confirm; setConfirm(null); c.del ? doDelete(c.row) : runAction(c.action, c.row); }}>
                {confirm.del ? 'Delete' : 'Confirm'}
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

function ErrorCard({ error, mod, onRetry }) {
  const notFound = error instanceof ApiError && error.status === 404;
  return (
    <div className="card error-card">
      <AlertTriangle size={22} />
      <div>
        <b>{error.status ? `${error.status} — ` : ''}{error.message}</b>
        {notFound ? (
          <p>The API has no route <code>{error.method} {mod.endpoint}</code>. Check the matching controller action and update the <code>endpoint</code> for “{mod.title}” in <code>src/modules.js</code>.</p>
        ) : error.status === 401 || error.status === 403 ? (
          <p>Your account is not allowed to call <code>{mod.endpoint}</code>. Check the role on that controller.</p>
        ) : (
          <p>Request: <code>{error.method} {error.url}</code></p>
        )}
        <button className="btn ghost small" onClick={onRetry}>Try again</button>
      </div>
    </div>
  );
}

function Drawer({ mod, state, sample, onClose, onSaved }) {
  const toast = useToast();
  const editing = state.mode === 'edit';
  const source = editing ? state.row : sample;
  const isBuses = mod?.key === 'buses';
  // A module can give a separate, shorter field list for editing (`editFields`)
  const fieldList = editing && mod?.editFields ? mod.editFields : mod?.fields;

  const defs = useMemo(() => {
    let list;
    if (fieldList) {
      list = fieldList.map((f) => ({ ...f, type: inferType(f.name, source?.[f.name], f) }));
      // Extra columns of the row are appended on edit, unless the module says `noExtras`
      if (editing && state.row && !mod?.noExtras) {
        Object.keys(state.row).forEach((k) => {
          if (isHidden(mod, k)) return;                         // skip columns listed in modules.js
          if (isBuses && OMIT_BUS_FIELD.test(k)) return;
          if (AUDIT_FIELD.test(k)) return;                      // never show "created at" in a form
          if (k !== getIdKey(state.row) && !list.find((f) => f.name === k))
            list.push({ name: k, type: inferType(k, state.row[k]) });
        });
      }
    } else if (Array.isArray(state.schema) && state.schema.length > 0) {
      list = state.schema
        .filter((c) => !isHidden(mod, c.name))
        .filter((c) => editing || !AUDIT_FIELD.test(c.name))
        .map((c) => ({
          name: c.name,
          type: /duration.*minutes$/i.test(c.name) ? 'duration' : c.type,   // Hours + Minutes boxes
        }));
    } else {
      const idKey = getIdKey(source || {});
      list = Object.keys(source || {})
        .filter((k) => !isHidden(mod, k))
        .filter((k) => k !== idKey && (editing || !AUDIT_FIELD.test(k)))
        .map((k) => ({ name: k, type: inferType(k, source[k]) }));
    }
    return list;
  }, [fieldList, mod, source, editing, state.row, state.schema, isBuses]);

  // Dropdowns that load their choices from the API (see `optionsFrom` in modules.js)
  const [remote, setRemote] = useState({});
  useEffect(() => {
    (fieldList || []).forEach((f) => {
      if (!f.optionsFrom) return;
      api(f.optionsFrom.endpoint)
        .then((data) => {
          const opts = asList(data).map((r) => ({ value: r[f.optionsFrom.value], label: f.optionsFrom.label(r) }));
          setRemote((prev) => ({
            ...prev,
            // an empty list says so, instead of showing a blank dropdown
            [f.name]: opts.length ? opts : [{ value: '', label: f.optionsFrom.empty || 'No options available' }],
          }));
        })
        .catch(() => {
          // the API route is missing or failed — say so instead of leaving a blank dropdown
          setRemote((prev) => ({ ...prev, [f.name]: [{ value: '', label: 'Could not load the list — check the API' }] }));
        });
    });
  }, [fieldList]);

  const [vals, setVals] = useState(() => {
    const o = {};
    defs.forEach((d) => {
      let initial = editing ? state.row?.[d.name] : d.default;      // `default` is set in modules.js
      if (editing && isBuses && d.name === 'busNumber' && (initial == null || initial === '')) {
        initial = state.row?.busName;
      }
      o[d.name] = toInputValue(d.type, initial);
    });
    return o;
  });

  const [busy, setBusy] = useState(false);

  const payload = () => {
    const o = {};
    defs.forEach((d) => {
      if (!editing && AUDIT_FIELD.test(d.name)) return;
      const raw = vals[d.name];
      const v = d.numeric
        ? (raw === '' || raw == null ? null : Number(raw))       // numeric dropdowns send a number
        : fromInputValue(d.type, raw);
      if (v === null && d.type === 'password' && editing) return;
      if (!editing && (v === null || v === '')) return;
      o[d.name] = d.name === 'roleId' && v !== null && v !== '' ? Number(v) : v;
    });
    return o;
  };

  async function save(e) {
    e.preventDefault();
    // fields marked `required: true` in modules.js must be filled in
    const missing = defs.find((d) => d.required && (vals[d.name] === '' || vals[d.name] == null));
    if (missing) return toast('error', `${missing.label || prettyKey(missing.name)} is required.`);

    const body = payload();
    setBusy(true);
    try {
      if (editing) {
        await api(`${mod.endpoint}/${getId(state.row)}`, {
          method: 'PUT',
          body: { ...body, ...(getIdKey(state.row) ? { [getIdKey(state.row)]: getId(state.row) } : {}) },
        });
      } else {
        await api(mod.createEndpoint || mod.endpoint, { method: 'POST', body });
      }
      toast('success', editing ? 'Changes saved' : 'Created successfully');
      onSaved();
    } catch (err) {
      toast('error', err.message);
      setBusy(false);
    }
  }

  return (
    <div className="modal-wrap right" onClick={onClose}>
      <form className="drawer" onClick={(e) => e.stopPropagation()} onSubmit={save}>
        <div className="drawer-head">
          <h3>{editing ? 'Edit' : 'New'} · {mod?.title || ''}</h3>
          <button type="button" className="icon-btn" onClick={onClose}><X size={18} /></button>
        </div>
        <div className="drawer-body">
          {defs.length ? (
            defs.map((d) => (
              <Field
                key={d.name}
                name={d.name}
                label={d.label}
                type={d.type}
                options={remote[d.name] ?? d.options ?? []}
                value={vals[d.name] ?? ''}
                onChange={(v) => setVals((prev) => ({ ...prev, [d.name]: v }))}
              />
            ))
          ) : (
            <p className="dim">No fields configured for this form.</p>
          )}
        </div>
        <div className="drawer-foot" style={{ justifyContent: 'flex-end' }}>
          <button className="btn primary" disabled={busy}>
            {busy ? 'Saving…' : editing ? 'Save changes' : 'Create'}
          </button>
        </div>
      </form>
    </div>
  );
}