console.log('>>> PROXY CONFIG LOADED <<<');

export default {
  // Оба published-пути ведут к одному backend-эндпоинту /Profiles/sitemap.xml.
  '/profiles/sitemap.xml': {
    target: 'https://127.0.0.1:7010',
    changeOrigin: true,
    secure: false,
    rewrite: () => '/Profiles/sitemap.xml'
  },
  '/profiles-sitemap.xml': {
    target: 'https://127.0.0.1:7010',
    changeOrigin: true,
    secure: false,
    rewrite: () => '/Profiles/sitemap.xml'
  },
  // Sitemap журнала: каноничный путь из robots.txt и альтернативный вложенный.
  // Оба ведут к /Journal/sitemap.xml на LP.Server (не к LP.Journal).
  '/journal-sitemap.xml': {
    target: 'https://127.0.0.1:7010',
    changeOrigin: true,
    secure: false,
    rewrite: () => '/Journal/sitemap.xml'
  },
  '/journal/sitemap.xml': {
    target: 'https://127.0.0.1:7010',
    changeOrigin: true,
    secure: false,
    rewrite: () => '/Journal/sitemap.xml'
  },
  '/journal-api': {
    target: 'https://127.0.0.1:7020',
    changeOrigin: true,
    secure: false,
    rewrite: (path) => path.replace(/^\/journal-api/, ''),
    configure: (proxy, options) => {
      proxy.on('error', (err, req, res) => {
        console.log('[Journal Proxy Error]', err.message);
      });
    }
  },
  '/api': {
    target: 'https://127.0.0.1:7010',
    changeOrigin: true,
    secure: false,
    rewrite: (path) => path.replace(/^\/api/, ''),
    configure: (proxy, options) => {
      proxy.on('error', (err, req, res) => {
        console.log('[Proxy Error]', err.message);
      });
      proxy.on('proxyReq', (proxyReq, req, res) => {
        //console.log('[Proxy Req]', req.method, req.url, '->', options.target + proxyReq.path);
      });
      proxy.on('proxyRes', (proxyRes, req, res) => {
        //console.log('[Proxy Res]', proxyRes.statusCode, req.url);
      });
    }
  },
  '/hub': {
    target: 'https://127.0.0.1:5000',
    changeOrigin: true,
    secure: false,
    ws: true,
    rewrite: (path) => path.replace(/^\/hub/, ''),
    configure: (proxy, options) => {
      proxy.on('error', (err, req, res) => {
        console.log('[Proxy Error]', err.message);
      });
      proxy.on('proxyReq', (proxyReq, req, res) => {
        console.log('[Proxy Req]', req.method, req.url, '->', options.target + proxyReq.path);
      });
      proxy.on('proxyRes', (proxyRes, req, res) => {
        console.log('[Proxy Res]', proxyRes.statusCode, req.url);
      });
    }
  }
};
