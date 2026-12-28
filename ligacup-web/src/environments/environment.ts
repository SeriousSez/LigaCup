export const environment = {
    async mapsKey():Promise<string> {
        const response=await fetch('/maps.local.json',{cache:'no-store'});
        if(!response.ok)return '';
        const value=await response.json();return typeof value.mapsBrowserKey==='string'?value.mapsBrowserKey:'';
    },
    production: false,
    enquiriesEnabled: true,
    load: async () => {},
    apiBaseUrl: `http://${window.location.hostname}:5099`,
};
