import { defineConfig, loadEnv } from 'vite';
import react from '@vitejs/plugin-react';

// The dev server forwards every /api/... request to your ASP.NET Web API.
// secure:false lets it accept the self-signed https://localhost certificate,
// and because the browser only talks to Vite you do not need CORS while developing.
export default defineConfig(({ mode }) => {
  const env = loadEnv(mode, process.cwd(), '');
  const target = env.VITE_API_URL || 'https://localhost:5105';
  return {
    plugins: [react()],
    server: {
      port: 5173,
      proxy: { '/api': { target, changeOrigin: true, secure: false } }
    }
  };
});