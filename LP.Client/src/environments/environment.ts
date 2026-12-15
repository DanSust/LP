// Этот файл заменяется на environment.prod.ts при production сборке
export const environment = {
  production: false,
  local: false,
  //apiUrl: 'https://127.0.0.1/api',
  //hubUrl: 'https://127.0.0.1/chat',
  apiUrl: '/api',
  journalApiUrl: '/journal-api',
  hubUrl: '/hub',
  useHttps: true,
  apiVersion: 'v1',
  timeout: 30000, // 30 секунд для разработки
  logLevel: 'debug'
};
