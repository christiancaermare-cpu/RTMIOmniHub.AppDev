import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { ArrowUpRight } from 'lucide-react';
import { api } from '../api';
import { useAuth } from '../auth';
import { MODULES, ROLE_LABEL } from '../modules';
import { asList } from '../utils';

function Counter({ to }) {
  const [n, setN] = useState(0);
  useEffect(() => {
    if (to == null) return;
    let raf, start;
    const step = (t) => {
      start ??= t;
      const p = Math.min((t - start) / 900, 1);
      setN(Math.round(to * (1 - Math.pow(1 - p, 3))));
      if (p < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [to]);
  return <>{to == null ? '–' : n}</>;
}

export default function Home() {
  const { user } = useAuth();
  const mods = MODULES[user.role];
  const [counts, setCounts] = useState({});

  // Live record counts for the first few list modules
  useEffect(() => {
    const lists = mods.filter((m) => !m.kind).slice(0, 4);
    Promise.allSettled(lists.map((m) => api(m.endpoint))).then((rs) => {
      const c = {};
      rs.forEach((r, i) => { if (r.status === 'fulfilled') c[lists[i].key] = asList(r.value).length; });
      setCounts(c);
    });
  }, [mods]);

  const hour = new Date().getHours();
  const greet = hour < 12 ? 'Good morning' : hour < 18 ? 'Good afternoon' : 'Good evening';
  const stats = mods.filter((m) => !m.kind).slice(0, 4);

  return (
    <div className="stack">
      <div className="hello">
        <div>
          <small className="mono">{ROLE_LABEL[user.role].toUpperCase()}</small>
          <h1>{greet}, <span>{user.name}</span></h1>
          <p>Here’s your terminal at a glance.</p>
        </div>
      </div>

      <div className="stats">
        {stats.map((m, i) => (
          <Link to={`/app/${m.key}`} key={m.key} className="stat card" style={{ animationDelay: `${i * 70}ms` }}>
            <m.icon size={20} />
            <b><Counter to={counts[m.key]} /></b>
            <span>{m.title}</span>
          </Link>
        ))}
      </div>

      <h3 className="section">Your tools</h3>
      <div className="tiles">
        {mods.map((m, i) => (
          <Link to={`/app/${m.key}`} key={m.key} className="tile card" style={{ animationDelay: `${i * 45}ms` }}>
            <div className="tile-icon"><m.icon size={22} /></div>
            <b>{m.title}</b>
            <p>{m.desc}</p>
            <ArrowUpRight size={18} className="go" />
          </Link>
        ))}
      </div>
    </div>
  );
}