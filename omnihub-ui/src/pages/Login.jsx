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
      {/* Left Hero Panel with Bus Terminal Route Animations & Floating Waves */}
      <div className="hero rtmi">
        <div className="hero-photo" />
        <div className="hero-tint" />
        <div className="hero-grid" />

        {/* Animated Bus Terminal Routes & Moving Bus Nodes */}
        <svg className="routes" viewBox="0 0 800 600" fill="none" preserveAspectRatio="none">
          <path
            id="rtmi-route-1"
            className="route-line"
            d="M-40 430 Q 210 250, 440 310 T 860 130"
            stroke="rgba(255,255,255,0.45)"
            strokeWidth="2.5"
            strokeDasharray="10 10"
          />
          <path
            id="rtmi-route-2"
            className="route-line reverse"
            d="M100 -30 Q 260 220, 480 280 T 840 460"
            stroke="rgba(255,211,107,0.4)"
            strokeWidth="2"
            strokeDasharray="8 10"
          />

          {/* Terminal Stop Pins */}
          <g className="terminal-pin">
            <circle cx="215" cy="308" r="10" fill="rgba(255,194,26,0.22)" />
            <circle cx="215" cy="308" r="4.5" fill="#ffc21a" />
          </g>
          <g className="terminal-pin">
            <circle cx="440" cy="310" r="12" fill="rgba(42,181,196,0.28)" />
            <circle cx="440" cy="310" r="5" fill="#fff" />
          </g>
          <g className="terminal-pin">
            <circle cx="645" cy="212" r="10" fill="rgba(255,194,26,0.22)" />
            <circle cx="645" cy="212" r="4.5" fill="#ffc21a" />
          </g>

          {/* Moving Bus Beacon 1 */}
          <g>
            <circle r="11" fill="rgba(255,159,10,0.3)">
              <animateMotion dur="14s" repeatCount="indefinite" rotate="auto">
                <mpath href="#rtmi-route-1" />
              </animateMotion>
            </circle>
            <rect x="-8" y="-4.5" width="16" height="9" rx="3" fill="#ffc21a">
              <animateMotion dur="14s" repeatCount="indefinite" rotate="auto">
                <mpath href="#rtmi-route-1" />
              </animateMotion>
            </rect>
          </g>

          {/* Moving Bus Beacon 2 */}
          <g>
            <circle r="9" fill="rgba(255,255,255,0.25)">
              <animateMotion dur="18s" repeatCount="indefinite" rotate="auto">
                <mpath href="#rtmi-route-2" />
              </animateMotion>
            </circle>
            <rect x="-7" y="-4" width="14" height="8" rx="2.5" fill="#ffffff">
              <animateMotion dur="18s" repeatCount="indefinite" rotate="auto">
                <mpath href="#rtmi-route-2" />
              </animateMotion>
            </rect>
          </g>
        </svg>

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

        <svg className="wave wave-b" viewBox="0 0 1440 320" preserveAspectRatio="none">
          <path d="M0,192L120,176C240,160,480,128,720,138.7C960,149,1200,203,1320,229.3L1440,256L1440,320L0,320Z" />
        </svg>
        <svg className="wave wave-a" viewBox="0 0 1440 320" preserveAspectRatio="none">
          <path d="M0,224L120,208C240,192,480,160,720,170.7C960,181,1200,235,1320,261.3L1440,288L1440,320L0,320Z" />
        </svg>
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