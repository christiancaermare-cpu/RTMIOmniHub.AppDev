export const prettyKey = (k) =>
  k.replace(/_/g, ' ').replace(/([a-z0-9])([A-Z])/g, '$1 $2').replace(/^./, (c) => c.toUpperCase());

export const getIdKey = (row) => {
  const keys = Object.keys(row || {});
  return keys.find((k) => /^id$/i.test(k)) || keys.find((k) => /id$/i.test(k));
};
export const getId = (row) => row?.[getIdKey(row)];

export const isIso = (v) => typeof v === 'string' && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(v);
export const toLocalInput = (v) => {
  if (!v) return '';
  const d = new Date(v);
  if (isNaN(d)) return '';
  const p = (n) => String(n).padStart(2, '0');
  return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}T${p(d.getHours())}:${p(d.getMinutes())}`;
};

export const money = (n) =>
  Number(n).toLocaleString('en-PH', { style: 'currency', currency: 'PHP' });

export function asList(data) {
  if (Array.isArray(data)) return data;
  if (data && typeof data === 'object') {
    const arr = Object.values(data).find(Array.isArray);
    if (arr) return arr;
    return [data];
  }
  return [];
}

export function printTicket(row) {
  const w = window.open('', '_blank', 'width=520,height=700');
  if (!w) return;
  const rows = Object.entries(row)
    .filter(([k]) => !/password|hash/i.test(k))
    .map(([k, v]) => `<tr><td>${prettyKey(k)}</td><td>${v == null ? '—' : isIso(v) ? new Date(v).toLocaleString() : v}</td></tr>`)
    .join('');
  w.document.write(`<!doctype html><title>Ticket</title><style>
    body{font-family:Arial,sans-serif;padding:24px;color:#111}
    .t{border:2px dashed #111;border-radius:14px;padding:20px}
    h1{margin:0 0 4px;font-size:22px} p{margin:0 0 14px;color:#555}
    table{width:100%;border-collapse:collapse} td{padding:7px 4px;border-bottom:1px solid #ddd;font-size:14px}
    td:first-child{color:#555;width:42%}
  </style><div class="t"><h1>RTMI OmniHub</h1><p>Bus ticket</p><table>${rows}</table></div>
  <script>window.onload=()=>window.print()</script>`);
  w.document.close();
}