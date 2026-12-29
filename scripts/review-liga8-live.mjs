// Loopback only. No account, browser cookie or organization token.
import { createRequire } from 'node:module';
import { createInterface } from 'node:readline';
const { HubConnectionBuilder, LogLevel } = createRequire(new URL('../ligacup-web/package.json', import.meta.url))('@microsoft/signalr');
const api = 'http://127.0.0.1:52808';
const clients = Array.from({length: 12}, (_, index) => {
  const hub = new HubConnectionBuilder().withUrl(api + '/hubs/live').configureLogging(LogLevel.None).build();
  const slug = index === 11 ? 'fjordlys-u13' : 'fjordlys-cup';
  const messages = [];
  hub.on('liveUpdate', update => messages.push(update));
  return {hub, slug, messages};
});
async function join({hub, slug}) {
  const start = performance.now();
  await hub.start();
  await hub.invoke('JoinTournament', slug);
  return Math.round(performance.now()-start);
}
const report = data => console.log(JSON.stringify(data));
try {
  report({join: await Promise.all(clients.map(join))});
  for await (const line of createInterface({input:process.stdin})) {
    if (line === 'stop') break;
    await new Promise(resolve => setTimeout(resolve,300));
    if (clients.some(c => c.messages.some(m => m.slug !== c.slug || JSON.stringify(m).includes('Private note'))))
      throw Error('Cross-tournament or private data');
    report({counts:clients.map(c => c.messages.length)});
    if (line === 'rejoin') {
      await Promise.all(clients.map(c => c.hub.stop()));
      clients.forEach(c => c.messages.length=0);
      report({rejoin:await Promise.all(clients.map(join))});
    }
  }
} finally {
  await Promise.all(clients.map(c => c.hub.stop()));
}
