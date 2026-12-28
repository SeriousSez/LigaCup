import assert from 'node:assert/strict';
import { test } from 'node:test';
import { draft, enquiries, enquiryTypes, statuses, required, submission } from '../src/app/core/enquiries';

test('club enquiries start undecided and do not require tournament details', () => {
  const request = submission(draft(), 'da');
  assert.equal(request.type, 'Tournament');
  assert.equal(request.preferredDate, null);
  assert.equal(request.teams, null);
  assert.equal(request.format, null);
  assert.equal(request.language, 'da');
  assert.equal('organizationId' in request || 'recipient' in request, false);
});

test('general and other enquiries leave hidden values out of the request without erasing the draft', () => {
  const data = draft();
  Object.assign(data, {preferredDate:'2027-04-04', ages:'U11', teams:16, format:'Outdoor', message:'Ændring\n<test>'});
  for (const type of ['General','Other'] as const) {
    data.type = type;
    const request = submission(data, 'en');
    for (const key of ['preferredDate','ages','teams','format']) assert.ok(!(key in request));
    assert.equal(request.message, data.message);
    assert.equal(request.language, 'en');
  }
  data.type = 'Tournament';
  assert.equal(submission(data, 'en').teams, 16);
});

test('switching topics changes the mandatory fields in both directions', () => {
  const d = draft();
  for (const type of [...enquiryTypes, 'Tournament'] as const) {
    d.type = type;
    const keys = (Object.keys(d) as (keyof typeof d)[]).filter(key => required(d.type, key));
    assert.deepEqual(keys, type === 'Tournament' ? ['club','name','email'] : ['name','email','message']);
  }
  assert.equal(enquiries.da.Tournament, 'Planlægning af fodboldstævne');
  assert.equal(enquiries.en.Tournament, 'Tournament organization');
  assert.equal(enquiries.da.copy, 'Kopiér reference');
  assert.equal(enquiries.en.copy, 'Copy reference');
});

test('every inbox state and form string is available in both languages', () => {
  assert.deepEqual(Object.keys(enquiries.da).sort(), Object.keys(enquiries.en).sort());
  for (const labels of Object.values(enquiries)) {
    assert.ok(Object.values(labels).every(s => s.trim().length));
    for (const key of [...enquiryTypes, ...statuses]) assert.ok(labels[key]);
  }
});
