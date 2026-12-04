import http from 'k6/http';
import { check, sleep } from 'k6';

const baseUrl = (__ENV.BASE_URL || 'http://localhost:5000').replace(/\/$/, '');
const apiKey = __ENV.TELEMETRY_API_KEY || '';

export const options = {
  scenarios: {
    factory_peak: {
      executor: 'constant-vus',
      vus: Number(__ENV.VUS || 30),
      duration: __ENV.DURATION || '2m',
    },
  },
  thresholds: {
    http_req_failed: ['rate<0.02'],
    http_req_duration: ['p(95)<1500'],
  },
};

export default function () {
  const dashboard = http.get(`${baseUrl}/`, { tags: { name: 'dashboard' } });
  check(dashboard, { 'dashboard returns 200': (r) => r.status === 200 });

  const payload = JSON.stringify({
    lineId: `LINE-0${(__VU % 3) + 1}`,
    metric: 'TemperatureC',
    value: 60 + ((__ITER + __VU) % 25),
  });
  const headers = { 'Content-Type': 'application/json' };
  if (apiKey) headers['X-Nexus-Key'] = apiKey;
  const ingest = http.post(`${baseUrl}/api/telemetry`, payload, { headers, tags: { name: 'telemetry-ingest' } });
  check(ingest, { 'telemetry accepted': (r) => r.status === 202 });
  sleep(1);
}
