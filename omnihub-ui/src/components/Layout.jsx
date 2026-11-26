import { useEffect, useState } from 'react';
import { NavLink, Outlet, useLocation } from 'react-router-dom';
import { LayoutGrid, LogOut, Menu, X } from 'lucide-react';
import { useAuth } from '../auth';
import { MODULES, ROLE_LABEL } from '../modules';

function Clock() {
  const [t, setT] = useState(new Date());
  useEffect(() => {
    const i = setInterval(() => setT(new Date()), 1000);
    return () => clearInterval(i);
  }, []);
  return (
    <div className="clock">
      <span>{t.toLocaleTimeString('en-GB')}</span>
      <small>{t.toLocaleDateString('en-PH', { weekday: 'short', day: '2-digit', month: 'short' })}</small>
    </div>
  );
}

export default function Layout() {
  const { user, logout } = useAuth();
  const [open, setOpen] = useState(false);
  const loc = useLocation();
  useEffect(() => setOpen(false), [loc.pathname]);
  const mods = MODULES[user.role];

  return (
    <div className="shell" data-role={user.role}>
      <aside className={'side' + (open ? ' open' : '')}>
        <div className="brand">
          <div className="logo">
            <span />
            <img src="/rtmi-logo.png" alt="RTMI" onError={(e) => { e.currentTarget.style.display = 'none'; }} />
          </div>
          <div>
            <b>OmniHub</b>
            <small>Rural Transit Mindanao Inc.</small>
          </div>
        </div>
        <nav>
          <NavLink to="/app" end className="nav">
            <LayoutGrid size={18} /> <span>Overview</span>
          </NavLink>
          <div className="nav-label">{ROLE_LABEL[user.role]}</div>
          {mods.map((m) => (
            <NavLink key={m.key} to={`/app/${m.key}`} className="nav">
              <m.icon size={18} /> <span>{m.title}</span>
            </NavLink>
          ))}
        </nav>
        <button className="nav logout" onClick={logout}>
          <LogOut size={18} /> <span>Sign out</span>
        </button>
      </aside>
      {open && <div className="scrim" onClick={() => setOpen(false)} />}

      <div className="main">
        <header className="top">
          <button className="icon-btn burger" onClick={() => setOpen(!open)}>
            {open ? <X size={20} /> : <Menu size={20} />}
          </button>
          <div className="who">
            <div className="avatar">{user.name.slice(0, 1).toUpperCase()}</div>
            <div>
              <b>{user.name}</b>
              <small>{ROLE_LABEL[user.role]}</small>
            </div>
          </div>
          <Clock />
        </header>
        <main key={loc.pathname} className="page">
          <Outlet />
        </main>
      </div>
    </div>
  );
}