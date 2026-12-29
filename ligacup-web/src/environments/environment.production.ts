const apiOrigins: Record<string, string> = {
    'https://ligacupfodbold.dk': 'https://api.ligacupfodbold.dk',
    'https://staging.ligacupfodbold.dk': 'https://staging.api.ligacupfodbold.dk',
};

export function validateRuntimeConfig(origin: string, value: unknown): string {
    if (!value || typeof value !== 'object' || Object.keys(value).some(k => !['apiBaseUrl','release','mapsBrowserKey'].includes(k)) || ('mapsBrowserKey' in value && typeof value.mapsBrowserKey !== 'string')
        || !('apiBaseUrl' in value) || typeof value.apiBaseUrl !== 'string'
        || !Object.hasOwn(apiOrigins, origin) || value.apiBaseUrl !== apiOrigins[origin]
        || !('release' in value) || typeof value.release !== 'string'
        || !/^[0-9a-f]{40}-[0-9]+-[0-9]+$/.test(value.release)) throw new Error('Invalid runtime configuration.');
    return value.apiBaseUrl;
}

export const environment = {
    browserKey:'',
    async mapsKey(){return this.browserKey;},
    production: true,
    get enquiriesEnabled() { return this.apiBaseUrl === apiOrigins['https://staging.ligacupfodbold.dk']; },
    apiBaseUrl: '',
    async load() {
        const response = await fetch('/runtime-config.json', { cache: 'no-store', redirect: 'error', signal: AbortSignal.timeout(10000), referrerPolicy: 'no-referrer' });
        if (!response.ok) throw new Error('Runtime configuration unavailable.');
        const config = await response.json();
        this.apiBaseUrl = validateRuntimeConfig(location.origin, config);
        this.browserKey = config.mapsBrowserKey ?? '';
        const meta = (name: string) => document.querySelector<HTMLMetaElement>('meta[name="' + name + '"]')?.content;
        await window.ligaStartup.ready(config, meta('ligacup-release'), meta('ligacup-contract'));
    },
};
