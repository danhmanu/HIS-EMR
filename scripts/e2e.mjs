// Chạy thử toàn luồng qua Gateway với dữ liệu thật trong MySQL. Cách dùng: node scripts/e2e.mjs
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';

const base = process.env.HIS_GATEWAY ?? 'http://localhost:5100';
const password = JSON.parse(readFileSync(new URL('../backend/config/local.json', import.meta.url))).Seed.DemoPassword;
let passed = 0;

async function call(token, method, path, body, expect = 200) {
  const r = await fetch(base + path, {
    method,
    headers: { ...(token && { authorization: `Bearer ${token}` }), ...(body && { 'content-type': 'application/json' }) },
    body: body && JSON.stringify(body),
  });
  const text = await r.text();
  const ok = Array.isArray(expect) ? expect.includes(r.status) : r.status === expect;
  assert.ok(ok, `${method} ${path}: nhận ${r.status}, cần ${expect}. ${text.slice(0, 400)}`);
  return text ? JSON.parse(text) : null;
}
async function until(what, probe) {
  const deadline = Date.now() + 15000;
  for (;;) {
    const v = await probe();
    if (v) return v;
    if (Date.now() > deadline) throw new Error('Hết thời gian chờ: ' + what);
    await new Promise(r => setTimeout(r, 200));
  }
}
const step = async (name, fn) => { await fn(); passed++; console.log('  đạt  ' + name); };
const login = async u => (await call(null, 'POST', '/api/auth/login', { userName: u, password })).token;

const [admin, reception, nurse, doctor, tech, pharma, cashier] =
  await Promise.all(['admin', 'tiepdon', 'dieuduong', 'bacsi', 'ktv', 'duocsi', 'thungan'].map(login));

const digits = String(Date.now()).slice(-10);
const patientInput = { fullName: 'Nguyễn Thị Thử ' + digits, dateOfBirth: '1975-05-20', gender: 'Female', citizenId: '07' + digits, phone: '09' + digits.slice(-8),
  address: 'TP. Hồ Chí Minh', allergies: ['Penicillin'], insurance: { number: 'GD479' + digits, validFrom: '2026-01-01', validTo: '2030-12-31' } };
let patient;

async function openEncounter(emergency = false) {
  const { id } = await call(reception, 'POST', '/api/emr/encounters', { patientId: patient, departmentCode: 'NOI', examServiceCode: 'KB01', reason: 'Đau đầu, chóng mặt', isEmergency: emergency, useInsurance: true }, 201);
  await call(doctor, 'POST', `/api/emr/encounters/${id}/start`);
  await call(doctor, 'PUT', `/api/emr/encounters/${id}/examination`, { history: 'Tăng huyết áp 3 năm', physicalExam: 'Tỉnh, tim đều', treatmentPlan: 'Ngoại trú', diagnoses: [{ icdCode: 'I10', isPrimary: true }] });
  return id;
}
const record = id => call(doctor, 'GET', `/api/emr/encounters/${id}`);
const account = id => call(cashier, 'GET', `/api/pay/accounts/${id}`, null, [200, 404]).then(a => (a?.lines ? a : null));
const sum = (a, status) => a.lines.filter(l => l.status === status).reduce((s, l) => s + l.patientAmount, 0);
const accountWith = (id, n) => until(`${n} khoản phí`, async () => { const a = await account(id); return a && a.lines.length >= n && a; });
const stock = async code => (await call(pharma, 'GET', '/api/pha/drugs?search=' + code)).find(d => d.code === code);
const prescribe = (id, items, extra = {}, expect = 201) => call(doctor, 'POST', `/api/emr/encounters/${id}/prescriptions`, { items, ...extra }, expect);
const dispenseOrder = (id, status) => until(`phiếu thuốc ${status}`, async () => (await call(pharma, 'GET', '/api/pha/dispense-orders')).find(o => o.id === id && o.status === status));

console.log('Bảo mật');
await step('Không có token bị từ chối, sai vai trò bị cấm', async () => {
  await call(null, 'GET', '/api/emr/patients', null, 401);
  await call(cashier, 'GET', '/api/emr/patients', null, 403);
  await call(reception, 'GET', `/api/emr/encounters/${crypto.randomUUID()}`, null, 403);
  await call(doctor, 'POST', `/api/pay/accounts/${crypto.randomUUID()}/payments`, { method: 'Cash', expectedAmount: 0 }, 403);
});
await step('Gateway không mở cổng event nội bộ; service từ chối khóa sai', async () => {
  await call(admin, 'POST', '/internal/events', { type: 'x', payload: '{}' }, 404);
  const r = await fetch('http://localhost:5103/internal/events', { method: 'POST', headers: { 'content-type': 'application/json', 'X-Internal-Key': 'sai' }, body: '{"type":"x","payload":"{}"}' });
  assert.equal(r.status, 401);
});

console.log('Luồng khám BHYT 80%');
await step('Tạo người bệnh, tìm không dấu, chặn trùng CCCD', async () => {
  patient = (await call(reception, 'POST', '/api/emr/patients', patientInput, 201)).id;
  const found = await call(reception, 'GET', '/api/emr/patients?search=' + encodeURIComponent('nguyen thi thu ' + digits));
  assert.equal(found[0].id, patient);
  assert.equal(found[0].insurance.coveragePercent, 80);
  await call(reception, 'POST', '/api/emr/patients', patientInput, 409);
});
let enc, order, rx, before;
await step('Tiếp đón, đo sinh hiệu, khám và chẩn đoán', async () => {
  enc = await openEncounter();
  await call(nurse, 'PUT', `/api/emr/encounters/${enc}/vitals`, { temperature: 36.8, pulse: 82, systolic: 150, diastolic: 95, heightCm: 158, weightKg: 60 });
  const e = await record(enc);
  assert.equal(e.vitals.bmi, 24);
  assert.equal(e.diagnoses[0].icdCode, 'I10');
});
await step('Chỉ định xét nghiệm, chưa trả tiền thì không trả được kết quả', async () => {
  [order] = await call(doctor, 'POST', `/api/emr/encounters/${enc}/orders`, { serviceCodes: ['XN02'] });
  await call(tech, 'POST', `/api/emr/service-orders/${order}/result`, { result: '5.6' }, 422);
});
await step('Kê thuốc dị ứng bị chặn; kê thuốc hợp lệ được nhận', async () => {
  const blocked = await prescribe(enc, [{ drugCode: 'AMOX500', quantity: 10, dosage: 'x' }], {}, 422);
  assert.match(blocked.title, /dị ứng/);
  before = await stock('AMLO5');
  rx = (await prescribe(enc, [{ drugCode: 'AMLO5', quantity: 30, dosage: 'Sáng 1 viên' }, { drugCode: 'VITC500', quantity: 10, dosage: 'Trưa 1 viên' }])).id;
});
await step('PHA giữ hàng, PAY tính đúng phần BHYT và phần người bệnh', async () => {
  await dispenseOrder(rx, 'AwaitingPayment');
  assert.equal((await stock('AMLO5')).available, before.available - 30);
  const a = await accountWith(enc, 4);
  // Khám 45.000×20% + Glucose 22.000×20% + Amlodipin 21.000×20% + Vitamin C 4.000 (ngoài BHYT)
  assert.equal(sum(a, 'Pending'), 9000 + 4400 + 4200 + 4000);
});
await step('Chưa trả tiền không cấp thuốc; thu sai số tiền bị chặn; thu đúng thành công', async () => {
  await call(pharma, 'POST', `/api/pha/dispense-orders/${rx}/dispense`, null, 422);
  await call(cashier, 'POST', `/api/pay/accounts/${enc}/payments`, { method: 'Cash', expectedAmount: 1 }, 422);
  await call(cashier, 'POST', `/api/pay/accounts/${enc}/payments`, { method: 'Cash', expectedAmount: 21600 }, 201);
  await call(cashier, 'POST', `/api/pay/accounts/${enc}/payments`, { method: 'Cash', expectedAmount: 21600 }, 422);
});
await step('Trả kết quả, cấp thuốc theo FEFO, trừ tồn kho', async () => {
  await until('chỉ định đã thanh toán', async () => (await record(enc)).orders[0].status === 'Paid');
  await call(tech, 'POST', `/api/emr/service-orders/${order}/result`, { result: 'Glucose 5.6 mmol/L', conclusion: 'Bình thường' });
  const o = await dispenseOrder(rx, 'ReadyToDispense');
  assert.match(o.lines.find(l => l.drugCode === 'AMLO5').reservations[0].lotNumber, /-A$/);
  await call(pharma, 'POST', `/api/pha/dispense-orders/${rx}/dispense`);
  const after = await stock('AMLO5');
  const onHand = d => d.batches.reduce((s, b) => s + b.onHand, 0);
  assert.equal(onHand(after), onHand(before) - 30);
  const card = await call(pharma, 'GET', `/api/pha/drugs/${after.id}/movements`);
  assert.equal(card[0].quantity, -30);
  await until('đơn đã cấp', async () => (await record(enc)).prescriptions[0].status === 'Dispensed');
});
await step('Ký bệnh án: khóa sửa, chữ ký hợp lệ, chỉ ghi bổ sung', async () => {
  await call(doctor, 'POST', `/api/emr/encounters/${enc}/sign`);
  await call(doctor, 'PUT', `/api/emr/encounters/${enc}/examination`, { physicalExam: 'sửa' }, 422);
  await prescribe(enc, [{ drugCode: 'PARA500', quantity: 1, dosage: 'x' }], {}, 422);
  await call(doctor, 'POST', `/api/emr/encounters/${enc}/addenda`, { content: 'Hẹn tái khám 4 tuần' });
  const e = await record(enc);
  assert.equal(e.signatureValid, true);
  assert.equal(e.addenda.length, 1);
  assert.ok((await call(admin, 'GET', `/api/emr/encounters/${enc}/access-log`)).some(l => l.action === 'Ký bệnh án'));
});

console.log('Luồng hủy và hoàn tiền');
await step('Hủy chỉ định đã trả tiền và phiếu thuốc đã trả tiền thì hoàn đúng số tiền', async () => {
  const id = await openEncounter();
  const [o] = await call(doctor, 'POST', `/api/emr/encounters/${id}/orders`, { serviceCodes: ['HA01'] });
  const start = await stock('LOSA50');
  const p = (await prescribe(id, [{ drugCode: 'LOSA50', quantity: 20, dosage: 'Sáng 1 viên' }])).id;
  const due = sum(await accountWith(id, 3), 'Pending');
  await call(cashier, 'POST', `/api/pay/accounts/${id}/payments`, { method: 'Transfer', expectedAmount: due }, 201);
  await dispenseOrder(p, 'ReadyToDispense');
  await call(doctor, 'POST', `/api/emr/service-orders/${o}/cancel`);
  await call(pharma, 'POST', `/api/pha/dispense-orders/${p}/cancel`, { reason: 'Người bệnh không lấy thuốc' });
  const refund = 68000 * 0.2 + 30000 * 0.2;
  await until('chờ hoàn tiền', async () => sum(await account(id), 'RefundDue') === refund);
  await call(cashier, 'POST', `/api/pay/accounts/${id}/refunds`, { method: 'Cash', expectedAmount: refund }, 201);
  assert.equal((await stock('LOSA50')).available, start.available);
  await until('EMR thấy đơn đã hủy', async () => (await record(id)).prescriptions[0].status === 'Cancelled');
});
await step('Hết thuốc: báo ngay, không lưu đơn, không giữ hàng; nhập kho xong thì kê được', async () => {
  const id = await openEncounter();
  const [drug, other] = [await stock('NACL09'), await stock('PARA500')];
  const need = drug.available + 5;
  const items = [{ drugCode: 'PARA500', quantity: 10, dosage: 'x' }, { drugCode: 'NACL09', quantity: need, dosage: 'Theo y lệnh' }];
  const refused = await prescribe(id, items, {}, 422);
  assert.ok(refused.title.includes(`cần ${need}, còn ${drug.available}`), refused.title);
  assert.equal((await record(id)).prescriptions.length, 0);
  assert.equal((await stock('PARA500')).available, other.available);
  assert.equal((await call(doctor, 'GET', '/api/pha/availability?codes=NACL09'))[0].available, drug.available);
  await call(pharma, 'POST', `/api/pha/drugs/${drug.id}/receipts`, { lotNumber: 'E2E' + digits, expiryDate: '2029-01-01', quantity: 5, reference: 'PN' + digits });
  const p = (await prescribe(id, items)).id;
  assert.equal((await stock('NACL09')).available, 0);
  await accountWith(id, 3);
  await call(pharma, 'POST', `/api/pha/dispense-orders/${p}/cancel`, { reason: 'Dọn dữ liệu thử' });
  assert.equal((await stock('NACL09')).available, need);
});
await step('EMR lưu lỗi sau khi giữ thuốc thì thuốc được trả lại', async () => {
  const id = await openEncounter();
  const start = (await stock('LORA10')).available;
  // Hai đơn cùng lúc trên một bệnh án: xung đột phiên bản làm đơn lưu sau thất bại.
  const statuses = await Promise.all([1, 2, 3].map(() => fetch(`${base}/api/emr/encounters/${id}/prescriptions`, {
    method: 'POST', headers: { authorization: `Bearer ${doctor}`, 'content-type': 'application/json' },
    body: JSON.stringify({ items: [{ drugCode: 'LORA10', quantity: 7, dosage: 'x' }] }) }).then(r => r.status)));
  const saved = statuses.filter(s => s === 201).length;
  assert.ok(saved >= 1 && saved < 3 && statuses.every(s => s === 201 || s === 409), statuses.join());
  assert.equal((await record(id)).prescriptions.length, saved);
  assert.equal((await stock('LORA10')).available, start - 7 * saved);
});
await step('Cấp cứu được làm xét nghiệm trước khi trả tiền', async () => {
  const id = await openEncounter(true);
  const [o] = await call(doctor, 'POST', `/api/emr/encounters/${id}/orders`, { serviceCodes: ['XN01'] });
  await call(tech, 'POST', `/api/emr/service-orders/${o}/result`, { result: 'Bạch cầu 9.8 G/L' });
});

console.log('Xung đột đồng thời');
await step('10 đơn tranh 50 viên: đúng 5 đơn được lưu, 5 bác sĩ được báo thiếu', async () => {
  const code = 'T' + digits;
  const { id: drugId } = await call(pharma, 'POST', '/api/pha/drugs', { code, name: 'Thuốc thử ' + digits, activeIngredient: 'Thử', unit: 'Viên', unitPrice: 100, insuranceCovered: true, minStock: 0 }, 201);
  await call(pharma, 'POST', `/api/pha/drugs/${drugId}/receipts`, { lotNumber: 'L1', expiryDate: '2029-01-01', quantity: 50 });
  await until('EMR nhận danh mục thuốc', async () => (await call(doctor, 'GET', '/api/emr/drugs?search=' + code)).length === 1);
  const ids = await Promise.all(Array.from({ length: 10 }, () => openEncounter()));
  const replies = await Promise.all(ids.map(id => fetch(`${base}/api/emr/encounters/${id}/prescriptions`, {
    method: 'POST', headers: { authorization: `Bearer ${doctor}`, 'content-type': 'application/json' },
    body: JSON.stringify({ items: [{ drugCode: code, quantity: 10, dosage: 'x' }] }) }).then(r => r.status)));
  assert.equal(replies.filter(s => s === 201).length, 5, replies.join());
  assert.equal(replies.filter(s => s === 422).length, 5, replies.join());
  assert.equal((await stock(code)).available, 0);
});
await step('Hai lần bấm thu tiền cùng lúc chỉ lập một biên lai', async () => {
  const id = await openEncounter();
  await accountWith(id, 1);
  const statuses = await Promise.all([1, 2, 3].map(() => fetch(`${base}/api/pay/accounts/${id}/payments`, {
    method: 'POST', headers: { authorization: `Bearer ${cashier}`, 'content-type': 'application/json' }, body: '{"method":"Cash","expectedAmount":9000}' }).then(r => r.status)));
  assert.equal(statuses.filter(s => s === 201).length, 1, statuses.join());
  assert.equal((await account(id)).payments.length, 1);
});
console.log(`\nĐạt ${passed}/${passed} bước.`);
