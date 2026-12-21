import { defineConfig } from 'vite'
import react from '@vitejs/plugin-react'

// The ASP.NET Core app serves the built files from wwwroot, so the site and
// the API share one origin (cookies without CORS, one address to whitelist).
export default defineConfig({
  plugins: [react()],
  build: { outDir: '../src/SederBabayit.Api/wwwroot', emptyOutDir: true },
  server: { proxy: { '/api': 'http://localhost:5080' } }
})
