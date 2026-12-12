import { environment } from '../../environments/environment';

export interface Point {lat:number; lng:number}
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
let loading:Promise<Maps>|undefined;
export async function googleMaps(language:string):Promise<Maps> {
  if(window.google?.maps)return window.google.maps;
  const key=await environment.mapsKey();
  if(!key)throw new Error('unavailable');
  if(loading)return loading;
  loading=new Promise<Maps>((resolve,reject)=>{
    const script=document.createElement('script');
    const finish=(ok:boolean)=>{
      clearTimeout(timer);
      delete window.ligaCupMapsReady;
      if(ok && window.google?.maps)resolve(window.google.maps);
      else {script.remove();reject(new Error('unavailable'));}
    };
    const timer=setTimeout(()=>finish(false),12000);
    window.ligaCupMapsReady=()=>finish(true);
    window.gm_authFailure=()=>{window.dispatchEvent(new Event('ligacup-maps-error'));finish(false);};
    script.onerror=()=>finish(false);
    script.async=true;
    script.referrerPolicy='strict-origin-when-cross-origin';
    script.src='https://maps.googleapis.com/maps/api/js?'+new URLSearchParams({key,v:'weekly',language,region:'DK',loading:'async',callback:'ligaCupMapsReady'});
    document.head.appendChild(script);
  }).catch(error=>{loading=undefined;throw error;});
  return loading;
}

export function addressFields(place:GooglePlace){
  const part=(type:string)=>place.addressComponents?.find(c=>c.types.includes(type))?.longText??'';
  const street=[part('route'),part('street_number')].filter(Boolean).join(' ');
  return {name:place.types?.some(type=>type==='establishment'||type==='point_of_interest')?place.displayName??'':'',
    street,postalCode:part('postal_code'),city:part('postal_town')||part('locality')||part('sublocality'),country:part('country')};
}
function point(value:Position):Point {
  return {lat:typeof value.lat==='function'?value.lat():value.lat,lng:typeof value.lng==='function'?value.lng():value.lng};
}
export async function displayMarker(host:HTMLElement, target:MapLocation, language:string, title:string, signal:AbortSignal,
  onMove?:(value:Point)=>void){
  const maps=await googleMaps(language);
  let center:Position|undefined;
  if(target.latitude!=null && target.longitude!=null)center={lat:target.latitude,lng:target.longitude};
  else if(target.placeId){
    const {Place}=await maps.importLibrary('places');
    const place=new Place({id:target.placeId});
    await place.fetchFields({fields:['location']});
    center=place.location;
  }else if(target.query){
    const {Place}=await maps.importLibrary('places');
    const result=await Place.searchByText({textQuery:target.query,fields:['location'],maxResultCount:1,region:'dk'});
    center=result.places[0]?.location;
  }
  if(!center)throw new Error('unknown-location');
  const [{Map},{AdvancedMarkerElement}]=await Promise.all([maps.importLibrary('maps'),maps.importLibrary('marker')]);
  if(signal.aborted)return;
  const map=new Map(host,{center,zoom:17,mapId:'DEMO_MAP_ID',streetViewControl:false,mapTypeControl:false});
  const marker=new AdvancedMarkerElement({map,position:center,gmpDraggable:!!onMove,title});
  const listener=onMove?marker.addListener('dragend',()=>onMove(point(marker.position))):null;
  signal.addEventListener('abort',()=>{listener?.remove();marker.map=null;host.replaceChildren();},{once:true});
}
