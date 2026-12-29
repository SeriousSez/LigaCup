// Input comes from the local synthetic fixture only. Do not log session credentials.
import { createRequire } from 'node:module';
import { readFileSync } from 'node:fs';
import assert from 'node:assert/strict';
const {HubConnectionBuilder,LogLevel}=createRequire(new URL('../ligacup-web/package.json',import.meta.url))('@microsoft/signalr');
const token=readFileSync(0,'utf8').trim();
const hub=new HubConnectionBuilder().withUrl('http://127.0.0.1:52909/hubs/live',{
  accessTokenFactory:()=>token
}).configureLogging(LogLevel.None).build();
await hub.start();
try {
  await assert.rejects(hub.invoke('JoinWorkspace','fjordlys-cup',1),/Workspace unavailable/);
  await assert.rejects(hub.invoke('JoinTournament','unpublished-cup'),/Tournament unavailable/);
  await hub.invoke('JoinTournament','fjordlys-cup');
} finally { await hub.stop(); }
