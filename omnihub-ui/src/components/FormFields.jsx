import { isIso, prettyKey, toLocalInput } from '../utils';

// Work out an input type from a hint ({type}) or from the sample value.
export function inferType(name, value, hint) {
  if (/duration.*minutes$/i.test(name)) return 'duration';   // MOVED to the top
  if (hint?.type) return hint.type;
  if (/password|hash/i.test(name)) return 'password';
  if (typeof value === 'boolean') return 'checkbox';
  if (typeof value === 'number') return 'number';
  if (isIso(value) || (/(date|time)$/i.test(name) && typeof value === 'string' && value.includes('T'))) return 'datetime';
  if (/(message|comment|description|response|notes)/i.test(name)) return 'textarea';
  return 'text';
}

export function toInputValue(type, v) {
  if (type === 'checkbox') return !!v;
  if (v == null || Number.isNaN(v)) return '';
  if (type === 'datetime') return toLocalInput(v);
  if (type === 'date') return String(v).slice(0, 10);
  return v;
}

export function fromInputValue(type, v) {
  if (type === 'checkbox') return !!v;
  if (v === '' || v == null) return null;
  if (type === 'number' || type === 'duration') {            // CHANGED: duration saves as a number
    const num = Number(v);
    return Number.isNaN(num) ? null : num;
  }
  if (type === 'datetime') {
    const d = new Date(v);
    return Number.isNaN(d.getTime()) ? null : d.toISOString();
  }
  if (typeof v === 'string') {
    const trimmed = v.trim();
    return trimmed === '' ? null : trimmed;
  }
  return v;
}

// NEW: Hours + Minutes boxes that save as total minutes
function DurationInput({ value, onChange }) {
  const total = value === '' || value == null ? null : Number(value);
  const hours = total == null ? '' : Math.floor(total / 60);
  const mins = total == null ? '' : total % 60;

  const update = (h, m) => {
    if (h === '' && m === '') return onChange('');
    onChange((Number(h) || 0) * 60 + (Number(m) || 0));
  };

  return (
    <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 10 }}>
      <input
        type="number"
        min="0"
        placeholder="Hours"
        value={hours}
        onChange={(e) => update(e.target.value, mins)}
      />
      <input
        type="number"
        min="0"
        max="59"
        placeholder="Minutes"
        value={mins}
        onChange={(e) => update(hours, e.target.value)}
      />
    </div>
  );
}

export function Field({ name, type: typeProp, options = [], value, onChange }) {
  const type = /duration.*minutes$/i.test(name) ? 'duration' : typeProp;   // NEW
  const label = type === 'duration' ? 'Estimated Duration (Hours & Minutes)' : prettyKey(name);
  if (type === 'checkbox') {
    return (
      <label className="field check">
        <input
          type="checkbox"
          checked={!!value}
          onChange={(e) => onChange(e.target.checked)}
        />
        <span>{label}</span>
      </label>
    );
  }

  return (
    <label className="field">
      <span>{label}</span>
      {type === 'textarea' ? (
        <textarea
          rows={4}
          value={value ?? ''}
          onChange={(e) => onChange(e.target.value)}
        />
      ) : type === 'duration' ? (                              // NEW
        <DurationInput value={value} onChange={onChange} />
      ) : type === 'select' ? (
        <select
          value={value ?? ''}
          onChange={(e) => onChange(e.target.value)}
        >
          <option value="">Select…</option>
          {(options ?? []).map((o) => (
            <option key={o} value={o}>
              {o}
            </option>
          ))}
        </select>
      ) : (
        <input
          type={type === 'datetime' ? 'datetime-local' : type}
          min={type === 'number' ? 1 : undefined}
          step={type === 'number' ? 'any' : undefined}
          value={value ?? ''}
          onChange={(e) => {
            const raw = e.target.value;
            if (type === 'number') {
              if (raw === '') return onChange('');
              const num = Number(raw);
              return onChange(Number.isNaN(num) ? '' : num);
            }
            return onChange(raw);
          }}
        />
      )}
    </label>
  );
}