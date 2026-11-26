import { useParams, Navigate } from 'react-router-dom';
import { useAuth } from '../auth';
import { MODULES } from '../modules';
import ModulePage from './ModulePage';
import ProfilePage from './ProfilePage';
import VerifyPage from './VerifyPage';

export default function ModuleRouter() {
  const { key } = useParams();
  const { user } = useAuth();
  const mod = MODULES[user.role].find((m) => m.key === key);
  if (!mod) return <Navigate to="/app" replace />;
  // key={mod.key} resets the page state when you switch modules
  if (mod.kind === 'profile') return <ProfilePage key={mod.key} mod={mod} />;
  if (mod.kind === 'verify') return <VerifyPage key={mod.key} mod={mod} />;
  return <ModulePage key={mod.key} mod={mod} />;
}