/** Only an origin and a persisted public ID may enter shared links. */
export function publicLink(origin: string, id: number, development = false): string {
  const url = new URL(origin);
  const local = development && ['127.0.0.1', 'localhost', '[::1]'].includes(url.hostname)
    && ['http:', 'https:'].includes(url.protocol);
  const hosted = ['https://ligacupfodbold.dk', 'https://staging.ligacupfodbold.dk'].includes(origin);
  if (origin !== url.origin || !local && !hosted || !Number.isSafeInteger(id) || id < 1 || id > 2147483647)
    throw new Error('Invalid public tournament address');
  return origin + '/t/' + id;
}
