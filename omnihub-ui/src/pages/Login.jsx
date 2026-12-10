import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useAuth } from '../auth';

function EyeIcon({ open }) {
  return open ? (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94" />
      <path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19" />
      <line x1="1" y1="1" x2="23" y2="23" />
    </svg>
  ) : (
    <svg width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2" strokeLinecap="round" strokeLinejoin="round">
      <path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z" />
      <circle cx="12" cy="12" r="3" />
    </svg>
  );
}

function Wheel({ x }) {
  return (
    <g transform={`translate(${x} 138)`}>
      <circle r="28" fill="#14181d" />
      <circle r="23" fill="#111" />
      <g className="rs-wheel">
        <circle r="14" fill="#dfe5e8" />
        {[0, 60, 120, 180, 240, 300].map((a) => (
          <circle key={a} cy="-8" r="2.5" fill="#607d8b" transform={`rotate(${a})`} />
        ))}
        <circle r="4" fill="#90a4ae" />
      </g>
    </g>
  );
}

function RoadScene() {
  return (
    <div className="rs" aria-hidden="true">
      <style>{`
        body:has(.auth)::before, body:has(.auth)::after { content: none !important; }
        .rs { position: absolute; left: 0; right: 0; bottom: 0; height: 240px; overflow: hidden; pointer-events: none; }
        .rs-grass { position: absolute; left: 0; right: 0; bottom: 110px; height: 34px; background: #4f8a4b; }
        .rs-road { position: absolute; left: 0; right: 0; bottom: 0; height: 110px; background: #2b3236; border-top: 6px solid #cfd8dc; }
        .rs-road::after { content: ""; position: absolute; left: 0; right: 0; top: 48px; height: 7px;
          background: linear-gradient(90deg, #ffc21a 55%, transparent 55%) 0 0 / 100px 100% repeat-x;
          animation: rs-road .6s linear infinite; }
        .rs-lane { position: absolute; left: 0; bottom: 34px; width: 100%; animation: rs-drive 11s linear infinite; }
        .rs-bus { display: block; width: 470px; height: auto; }
        .rs-body { animation: rs-bounce .45s ease-in-out infinite alternate; }
        .rs-wheel { animation: rs-spin .7s linear infinite; }
        @keyframes rs-road { to { background-position: -100px 0; } }
        @keyframes rs-drive { from { transform: translateX(-480px); } to { transform: translateX(100%); } }
        @keyframes rs-bounce { to { transform: translateY(2px); } }
        @keyframes rs-spin { to { transform: rotate(360deg); } }
        @media (prefers-reduced-motion: reduce) {
          .rs *, .rs *::after { animation: none !important; }
          .rs-lane { transform: translateX(60px); }
        }
      `}</style>
      <div className="rs-grass" />
      <div className="rs-road" />
      <div className="rs-lane">
        <svg className="rs-bus" viewBox="0 0 480 170">
          <ellipse cx="228" cy="163" rx="220" ry="6" fill="rgba(0,0,0,0.35)" />
          <g className="rs-body">
            <rect x="60" y="8" width="150" height="12" rx="5" fill="#d9dde0" />
            {/* body */}
            <path d="M10 138V34Q12 18 32 16H398Q424 18 438 52L452 96Q458 108 456 132Q455 140 444 140H18Q10 140 10 138Z" fill="#e8262d" />
            <path d="M24 23H396" stroke="#ff7a7e" strokeWidth="3" strokeLinecap="round" />
            {/* tinted windows and windshield */}
            <path d="M18 34Q20 28 30 28H396Q418 30 430 58L444 100H398L384 78H18Z" fill="#14181d" />
            {[24, 70, 128, 186, 244, 302].map((x, i) => (
              <rect key={x} x={x} y="33" width={i ? 54 : 42} height="40" rx="3" fill="#4d7186" />
            ))}
            <path d="M40 33h16L38 73H24zM150 33h20l-18 40h-20zM268 33h20l-18 40h-20z" fill="rgba(255,255,255,0.18)" />
            <path d="M398 32Q418 36 427 60L439 95H404L398 82Z" fill="#7fa9bd" />
            {/* door */}
            <rect x="358" y="31" width="38" height="107" rx="4" fill="#e8262d" stroke="#14181d" strokeWidth="3" />
            <rect x="363" y="36" width="28" height="42" rx="2" fill="#4d7186" />
            <path d="M370 90q18 2 18 18t-18 22z" fill="#14181d" />
            {/* side stripes and name */}
            <path d="M16 86Q44 140 112 136Q148 134 170 118Q140 130 100 128Q52 122 26 86Z" fill="#1f4fb8" />
            <path d="M46 80Q76 122 130 118Q158 114 176 98Q148 112 118 110Q80 106 60 80Z" fill="#ffd21f" />
            <path d="M66 104Q96 78 138 100Q100 90 66 104Z" fill="#fff" />
            <path d="M118 104Q142 94 162 112Q174 128 190 136Q164 130 152 114Q140 102 118 104Z" fill="#1f4fb8" />
            <text x="192" y="100" fontSize="15" fontStyle="italic" letterSpacing="1.5" fill="#fff">RURAL TRANSIT</text>
            {/* grille, lights, bumper */}
            <rect x="18" y="108" width="18" height="24" rx="2" fill="#9c161b" />
            <path d="M424 112q18 0 28 10l-2 6q-18-2-26-16z" fill="#f4fbff" />
            <rect x="404" y="132" width="52" height="8" rx="3" fill="#b5171d" />
            <rect x="10" y="94" width="6" height="18" rx="2" fill="#ffb300" />
            {/* front mirror */}
            <path d="M414 36Q446 26 462 46L466 62" fill="none" stroke="#e8262d" strokeWidth="6" strokeLinecap="round" />
            <rect x="458" y="56" width="14" height="30" rx="7" fill="#e8262d" stroke="#9c161b" strokeWidth="2" />
          </g>
          <Wheel x={92} />
          <Wheel x={322} />
        </svg>
      </div>
    </div>
  );
}

export default function Login() {
  const { login, register } = useAuth();
  const navigate = useNavigate();

  const [tab, setTab] = useState('signin'); // 'signin' | 'register'
  const [showPw, setShowPw] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState('');
  const [success, setSuccess] = useState('');

  // Unified Sign-in (Passenger, Superadmin, Dispatcher, Ticketing)
  const [id, setId] = useState('');
  const [password, setPassword] = useState('');

  // Passenger-only registration
  const [username, setUsername] = useState('');
  const [mobileNumber, setMobileNumber] = useState('');
  const [regPassword, setRegPassword] = useState('');

  async function handleSignIn(e) {
    e.preventDefault();
    setError('');
    setSuccess('');
    setLoading(true);
    try {
      await login(id.trim(), password);
      navigate('/app', { replace: true });
    } catch (err) {
      setError(err?.message || 'Invalid username/Employee ID or password.');
      setId('');         // clears username / Employee ID
      setPassword('');   // clears password
      setShowPw(false);  // hides the password again
    } finally {
      setLoading(false);
    }
  }

  async function handleRegister(e) {
    e.preventDefault();
    setError('');
    setSuccess('');
    setLoading(true);
    try {
      await register({
        username: username.trim(),
        mobileNumber: mobileNumber.trim(),
        password: regPassword,
      });
      setSuccess('Passenger account created! You can now sign in.');
      setId(username.trim());
      setPassword('');
      setUsername('');
      setMobileNumber('');
      setRegPassword('');
      setTab('signin');
    } catch (err) {
      setError(err?.message || 'Registration failed. Please check your details.');
    } finally {
      setLoading(false);
    }
  }

  return (
    <div className="auth">
      {/* Left Hero Panel with Bus Terminal Bus and Road */}
      <div className="hero rtmi">
        <div className="hero-photo" />
        <div className="hero-tint" />
        <div className="hero-grid" />

        <div className="hero-copy">
          <span className="pill">RTMI OmniHub • Bus terminal system</span>
          <h1>
            <em>Rural Transit</em>
            <b>Mindanao</b>
            <b>
              Inc.
              <i />
            </b>
          </h1>
          <p>Book seats, dispatch trips and verify tickets from one control room.</p>
        </div>

        <RoadScene />
      </div>

      {/* Right Login / Passenger Register Panel */}
      <div className="panel">
        <div className="glass">
          <div className="brand-row">
            <div>
              <b>RTMI OmniHub</b>
              <small>Rural Transit Mindanao Inc.</small>
            </div>
          </div>

          <div className="tabs">
            <i style={{ transform: tab === 'register' ? 'translateX(100%)' : 'translateX(0)' }} />
            <button
              type="button"
              className={tab === 'signin' ? 'on' : ''}
              onClick={() => { setTab('signin'); setError(''); setSuccess(''); }}
            >
              Sign in
            </button>
            <button
              type="button"
              className={tab === 'register' ? 'on' : ''}
              onClick={() => { setTab('register'); setError(''); setSuccess(''); }}
            >
              Create account
            </button>
          </div>

          {error && <div className="toast err" style={{ marginBottom: 12 }}>{error}</div>}
          {success && <div className="toast ok" style={{ marginBottom: 12 }}>{success}</div>}

          {tab === 'signin' ? (
            <form onSubmit={handleSignIn} className="form">
              <h2>Welcome back</h2>
              <p className="muted">Sign in to open your dashboard.</p>

              <label className="field">
                <span>Username or Employee ID</span>
                <input
                  type="text"
                  placeholder="Enter username or Employee ID"
                  value={id}
                  onChange={(e) => setId(e.target.value)}
                  required
                />
              </label>

              <label className="field">
                <span>Password</span>
                <div className="pw-wrap">
                  <input
                    type={showPw ? 'text' : 'password'}
                    placeholder="••••••••••••"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    required
                  />
                  <button
                    type="button"
                    className="pw-eye"
                    onClick={() => setShowPw((v) => !v)}
                    aria-label={showPw ? 'Hide password' : 'Show password'}
                  >
                    <EyeIcon open={showPw} />
                  </button>
                </div>
              </label>

              <button type="submit" className="btn primary" style={{ width: '100%', marginTop: 8 }} disabled={loading}>
                {loading ? 'Signing in...' : 'Sign in →'}
              </button>
            </form>
          ) : (
            <form onSubmit={handleRegister} className="form">
              <h2>Create passenger account</h2>
              <p className="muted">Register as a passenger to book tickets and view schedules.</p>

              <label className="field">
                <span>Username</span>
                <input
                  type="text"
                  placeholder="Enter username"
                  value={username}
                  onChange={(e) => setUsername(e.target.value)}
                  required
                />
              </label>

              <label className="field">
                <span>Mobile Number</span>
                <input
                  type="tel"
                  placeholder="09XXXXXXXXX"
                  value={mobileNumber}
                  onChange={(e) => setMobileNumber(e.target.value)}
                  required
                />
              </label>

              <label className="field">
                <span>Password</span>
                <div className="pw-wrap">
                  <input
                    type={showPw ? 'text' : 'password'}
                    placeholder="Create a password"
                    value={regPassword}
                    onChange={(e) => setRegPassword(e.target.value)}
                    required
                  />
                  <button
                    type="button"
                    className="pw-eye"
                    onClick={() => setShowPw((v) => !v)}
                    aria-label={showPw ? 'Hide password' : 'Show password'}
                  >
                    <EyeIcon open={showPw} />
                  </button>
                </div>
              </label>

              <button type="submit" className="btn primary" style={{ width: '100%', marginTop: 8 }} disabled={loading}>
                {loading ? 'Creating account...' : 'Create account →'}
              </button>
            </form>
          )}
        </div>
      </div>
    </div>
  );
}