import { defineConfig } from 'vite';
import { fileURLToPath } from 'node:url';
export default defineConfig({
  root: fileURLToPath(new URL('../..', import.meta.url)),
  cacheDir: process.env.VITE_CACHE ?? '/tmp/echolot-creatures-vite',
  server: { port: 5371, host: '127.0.0.1', strictPort: true, hmr: false, watch: { ignored: ['**/node_modules/**', '**/docs/**', '**/public/assets/!(creatures)/**'] } },
  optimizeDeps: { include: ['three'], entries: ['tools/creatures/viewer.html'] },
});
