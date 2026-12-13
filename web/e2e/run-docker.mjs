// Chạy Playwright trên bộ e2e trong Docker (CSDL riêng EMS_E2E – dữ liệu thử không lẫn vào CSDL EMS dùng để giới thiệu).
// Trước đó: docker compose -f deploy/docker-compose.dev.yml -f deploy/docker-compose.app.yml --env-file deploy/.env --profile e2e up -d
//           rồi nạp dữ liệu mẫu một lần: powershell -File tools/dev-seed/seed-dev.ps1 -Api http://localhost:5081
// Dùng:     npm run e2e:docker [-- <tham số playwright, vd e2e/timeclock.e2e.ts>]
import { execFileSync, spawn } from 'node:child_process';

const apiPort = process.env.EMS_E2E_API_PORT ?? '5081';
const webPort = process.env.EMS_E2E_WEB_PORT ?? '5174';
const apiContainer = process.env.E2E_API_CONTAINER ?? 'deploy-ems-api-e2e-1';

function docker(...args) {
  return execFileSync('docker', args, { encoding: 'utf8', env: { ...process.env, MSYS_NO_PATHCONV: '1' } }).trim();
}

// Máy chấm công tự đẩy (ADMS): API trong container thấy yêu cầu từ máy này dưới IP cổng của mạng Docker mà container đang dùng.
let pushIp = process.env.E2E_CLOCK_PUSH_IP;
// Máy chấm công kết nối qua IP: API với tới máy giả lập (nghe 127.0.0.1 trên máy này) qua host.docker.internal.
let simHost = process.env.E2E_CLOCK_SIM_HOST;
try {
  if (!pushIp) {
    const networks = docker('inspect', apiContainer, '--format', '{{range .NetworkSettings.Networks}}{{.Gateway}} {{end}}');
    pushIp = networks.split(/\s+/).find(Boolean);
  }
  if (!simHost) simHost = docker('exec', apiContainer, 'getent', 'ahostsv4', 'host.docker.internal').split(/\s+/)[0];
} catch (e) {
  console.error(`Không đọc được thông tin container ${apiContainer} – đã chạy "--profile e2e up -d" chưa?\n${e.message}`);
  process.exit(2);
}

const env = {
  ...process.env,
  E2E_API_URL: `http://localhost:${apiPort}`,
  E2E_WEB_URL: `http://localhost:${webPort}`,
  E2E_CLOCK_PUSH_IP: pushIp,
  E2E_CLOCK_SIM_HOST: simHost,
};
console.log(`E2E trên Docker: API ${env.E2E_API_URL}, web ${env.E2E_WEB_URL}, IP máy đẩy ${pushIp}, máy giả lập ${simHost}`);
const child = spawn(process.execPath, ['node_modules/@playwright/test/cli.js', 'test', ...process.argv.slice(2)], { stdio: 'inherit', env });
child.on('exit', (code) => process.exit(code ?? 1));
