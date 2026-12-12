const apiOrigins: Record<string, string> = {
    'https://ligacupfodbold.dk': 'https://api.ligacupfodbold.dk',
    'https://staging.ligacupfodbold.dk': 'https://staging.api.ligacupfodbold.dk',
};

export function validateRuntimeConfig(origin: string, value: unknown): string {
    if (!value || typeof value !== 'object' || Object.keys(value).sort().join(',') !== 'apiBaseUrl,release'
        || !('apiBaseUrl' in value) || typeof value.apiBaseUrl !== 'string'
        || !Object.hasOwn(apiOrigins, origin) || value.apiBaseUrl !== apiOrigins[origin]
        || !('release' in value) || typeof value.release !== 'string'
        || !/^[0-9a-f]{40}-[0-9]+-[0-9]+$/.test(value.release)) throw new Error('Invalid runtime configuration.');
    return value.apiBaseUrl;
}

export const environment = {
    production: true,
    apiBaseUrl: '',
    async load() {
        const response = await fetch('/runtime-config.json', { cache: 'no-store', redirect: 'error' });
        if (!response.ok) throw new Error('Runtime configuration unavailable.');
        this.apiBaseUrl = validateRuntimeConfig(location.origin, await response.json());
        if (location.origin === 'https://staging.ligacupfodbold.dk') {
            const access = await fetch(this.apiBaseUrl + '/api/health', {
                credentials: 'include', cache: 'no-store', redirect: 'error',
            });
            if (access.status === 403) {
                location.replace('/staging-login.aspx');
                throw new Error('Staging sign-in required.');
            }
        }
    },
};
