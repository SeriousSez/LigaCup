// Match NewPasswordPolicy's Unicode scalar count. Never trim or slice the submitted value.
export function validNewPassword(value: string) {
  const count = Array.from(value).length;
  return count >= 12 && count <= 256 && /[^\p{White_Space}]/u.test(value);
}

export const validPassword = (value: string, confirmation: string) =>
  validNewPassword(value) && value === confirmation;
