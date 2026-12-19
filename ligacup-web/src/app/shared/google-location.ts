import { environment } from '../../environments/environment';

export interface Point {lat:number; lng:number}
export interface Prediction { text: { toString(): string }; toPlace(): GooglePlace }
type Position = Point | {lat():number; lng():number};
interface AddressComponent {types:string[]; longText:string; shortText:string}
export interface GooglePlace {
  id:string; displayName?:string; addressComponents?:AddressComponent[]; types?:string[]; location?:Position;
  fetchFields(options:{fields:string[]}):Promise<unknown>;
}
export interface MapLocation {latitude:number|null; longitude:number|null; placeId:string|null; query:string}
interface NativeMap {}
interface AdvancedMarker {
  map:NativeMap|null; position:Position;
  addListener(event:'dragend',listener:()=>void):{remove():void};
}
interface Maps {
  importLibrary(name:'places'):Promise<{
    AutocompleteSessionToken: new () => object;
    AutocompleteSuggestion: {
      fetchAutocompleteSuggestions(request: {
        input:string; includedRegionCodes:string[]; sessionToken:object; language:string;
      }): Promise<{suggestions:{placePrediction?:Prediction}[]}>;
    };
    PlaceAutocompleteElement:new (options:object)=>HTMLElement;
    Place:{
      new (options:{id:string}):GooglePlace;
      searchByText(request:{textQuery:string;fields:string[];maxResultCount:number;region:string}):Promise<{places:GooglePlace[]}>;
    };
  }>;
  importLibrary(name:'maps'):Promise<{Map:new (host:HTMLElement,options:object)=>NativeMap}>;
  importLibrary(name:'marker'):Promise<{AdvancedMarkerElement:new (options:object)=>AdvancedMarker}>;

}
declare global { interface Window {google?:{maps:Maps}; ligaCupMapsReady?:()=>void; gm_authFailure?:()=>void} }
const loading = new WeakMap<Window,Promise<Maps>>();
export async function googleMaps(language:string, context:Window=window, signal?:AbortSignal):Promise<Maps> {
  signal?.throwIfAborted();
  if(context.google?.maps)return context.google.maps;
  const key=await environment.mapsKey();
  signal?.throwIfAborted();
  if(!key)throw new Error('unavailable');
  const existing=loading.get(context);
  if(existing)return existing;
  const request=new Promise<Maps>((resolve,reject)=>{
    const script=context.document.createElement('script');
    const finish=(ok:boolean)=>{
      clearTimeout(timer);
      signal?.removeEventListener('abort',cancel);
      delete context.ligaCupMapsReady;
      if(ok && context.google?.maps)resolve(context.google.maps);
      else {script.remove();reject(new Error('unavailable'));}
    };
    const cancel=()=>finish(false);
    const timer=setTimeout(cancel,12000);
    signal?.addEventListener('abort',cancel,{once:true});
    context.ligaCupMapsReady=()=>finish(true);
    context.gm_authFailure=()=>{context.dispatchEvent(new Event('ligacup-maps-error'));finish(false);};
    script.onerror=cancel;
    script.async=true;
    script.referrerPolicy='strict-origin-when-cross-origin';
    script.src='https://maps.googleapis.com/maps/api/js?'+new URLSearchParams({key,v:'weekly',language,region:'DK',loading:'async',callback:'ligaCupMapsReady'});
    context.document.head.appendChild(script);
  }).catch(error=>{loading.delete(context);throw error;});
  loading.set(context,request);
  return request;
}

export function addressFields(place:GooglePlace){
  const part=(type:string)=>place.addressComponents?.find(c=>c.types.includes(type))?.longText??'';
  const street=[part('route'),part('street_number')].filter(Boolean).join(' ');
  return {name:place.types?.some(type=>type==='establishment'||type==='point_of_interest')?place.displayName??'':'',
    street,postalCode:part('postal_code'),city:part('postal_town')||part('locality')||part('sublocality'),country:part('country')};
}
export function point(value:Position):Point {
  return {lat:typeof value.lat==='function'?value.lat():value.lat,lng:typeof value.lng==='function'?value.lng():value.lng};
}
export async function displayMarker(host:HTMLElement, target:MapLocation, language:string, title:string, signal:AbortSignal,
  onMove?:(value:Point)=>void){
  const context=host.ownerDocument.defaultView;
  if(!context)throw new Error('unavailable');
  // Organizer tools share the top-level SDK. Each visitor map owns its iframe SDK.
  const maps=await googleMaps(language,context,context===window?undefined:signal);
  signal.throwIfAborted();
  let center:Position|undefined;
  if(target.latitude!=null && target.longitude!=null)center={lat:target.latitude,lng:target.longitude};
  else if(target.placeId){
    const {Place}=await maps.importLibrary('places');
    signal.throwIfAborted();
    const place=new Place({id:target.placeId});
    await place.fetchFields({fields:['location']});
    center=place.location;
  }else if(target.query){
    const {Place}=await maps.importLibrary('places');
    signal.throwIfAborted();
    const result=await Place.searchByText({textQuery:target.query,fields:['location'],maxResultCount:1,region:'dk'});
    center=result.places[0]?.location;
  }
  signal.throwIfAborted();
  if(!center)throw new Error('unknown-location');
  const [{Map},{AdvancedMarkerElement}]=await Promise.all([maps.importLibrary('maps'),maps.importLibrary('marker')]);
  if(signal.aborted)return;
  const map=new Map(host,{center,zoom:17,mapId:'DEMO_MAP_ID',streetViewControl:false,mapTypeControl:false});
  const marker=new AdvancedMarkerElement({map,position:center,gmpDraggable:!!onMove,title});
  const listener=onMove?marker.addListener('dragend',()=>onMove(point(marker.position))):null;
  signal.addEventListener('abort',()=>{listener?.remove();marker.map=null;host.replaceChildren();},{once:true});
}
