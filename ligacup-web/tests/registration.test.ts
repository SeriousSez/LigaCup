import assert from 'node:assert/strict';
import test from 'node:test';
import { blankAdult, validAdult } from '../src/app/core/registration';
import { countryName, countryOptions } from '../src/app/core/countries';
import { registrationText } from '../src/app/core/i18n/registration';

test('registration contact validation accepts international phone formatting and rejects incomplete adults',()=>{
  const adult = {name:'Test Coach',email:'coach@example.test',phone:'+44 (0)20 1234 5678'};
  assert.ok(validAdult(adult));
  for (const invalid of [blankAdult(), {...adult,name:' '}, {...adult,email:'coach'}, {...adult,phone:'()--'},
    {...adult,phone:'abc12345'}]) assert.equal(validAdult(invalid),false);
});
test('country picker uses unique ISO codes and translates names, including on historical organizer rows', () => {
  const options = countryOptions('da-DK');
  assert.equal(new Set(options.map(o => o.value)).size, 249);
  assert.equal(options.find(o => o.value === 'DK')?.label, 'Danmark');
  assert.equal(countryName('DK', 'en-GB'), 'Denmark');
  assert.equal(countryName('SE', 'da-DK'), 'Sverige');
  assert.equal(countryName('Historical free text', 'da-DK'), 'Historical free text');
});

test('both registration locales cover all review, receipt and availability states',()=>{
  assert.deepEqual(Object.keys(registrationText.da).sort(),Object.keys(registrationText.en).sort());
  for(const key of ['reviewChanged','Full','payment','privacy','received','retry'] as const)
    assert.notEqual(registrationText.en[key],registrationText.da[key]);
});
