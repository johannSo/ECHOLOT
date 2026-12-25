import { defineConfig } from 'vite';
export default defineConfig({ base: './', build: { target: 'es2022', chunkSizeWarningLimit: 3000, assetsInlineLimit: 0 }, worker: { format: 'es' }, server: { watch: { ignored: ['**/public/assets/**', '**/tools/**', '**/docs/**'] } } });
