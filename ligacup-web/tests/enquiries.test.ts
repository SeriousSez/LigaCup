import assert from 'node:assert/strict';
import { test } from 'node:test';
import { draft, enquiries, enquiryTypes, statuses, submission } from '../src/app/core/enquiries';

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

test('every inbox state and form string is available in both languages', () => {
  assert.deepEqual(Object.keys(enquiries.da).sort(), Object.keys(enquiries.en).sort());
  for (const labels of Object.values(enquiries)) {
    assert.ok(Object.values(labels).every(s => s.trim().length));
    for (const key of [...enquiryTypes, ...statuses]) assert.ok(labels[key]);
  }
});
