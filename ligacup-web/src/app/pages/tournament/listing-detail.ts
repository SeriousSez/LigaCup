import { DatePipe } from '@angular/common';
import { listingConditions, conditionText } from '../../core/playing-conditions';
import { unitPrice } from '../../core/commercial';
import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Listing, Offering, price, dateRange } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { capacityText } from '../../core/i18n/capacity';
import { registrationText } from '../../core/i18n/registration';
import { TournamentContacts } from './tournament-contacts';
import { LocationMap } from '../../shared/location-map';
import { environment } from '../../../environments/environment';

@Component({
 selector:'app-listing-detail', imports:[DatePipe,RouterLink,LocationMap,TournamentContacts],
 template:`
  @let l = listing();
  @if(!practicalOnly()){
  @if(!compact()){<section class="event event-banner">
    @if (l.coverUrl) { <img [src]="base + l.coverUrl" alt=""> }
    <div><p class="date">{{ dates(l,i.locale()) }}</p>
    <h1>{{ l.title }}</h1>@if(conditions(l,i.language()==='da');as text){<strong>{{ text }}</strong>}@if(l.summary){<p class="lead">{{ l.summary }}</p>}

    @if(l.details){<p class="prose">{{ l.details }}</p>}
    @if(l.venue || l.address || l.locationUrl){<p class="venue-address">
      @if(l.venue && l.address && l.venue!==l.address){<strong>{{ l.venue }}</strong> }
      @if(l.locationUrl){<a [href]="l.locationUrl" target="_blank" rel="noopener noreferrer">{{ l.address || l.venue || directions() }} ↗</a>}
      @else{ {{ l.address || l.venue }} }</p>}
    </div>
  </section>} @else {
    @if (l.summary) { <p class="lead">{{ l.summary }}</p> }
    @if (l.details) { <p class="prose">{{ l.details }}</p> }
  }
  @if(l.offerings.length){
    <section data-guide-target="categories" class="entries"><h2>{{ c().offerings }}</h2>
      <div class="options">@for(o of l.offerings; track o.id){
        <article class="card"><span class="availability" [attr.data-state]="o.availability === 'Open' && o.availableToNewTeams === 1 ? 'Limited' : o.availability">
          {{ o.canWait ? cap().wait : o.availability === 'Unavailable' && !l.registrationEnabled ? (i.language()==='da'?'Onlinetilmelding ikke tilgængelig':'Online registration unavailable') : o.availability === 'Full' ? cap().full : o.availability !== 'Open' ? c()[o.availability] :
              o.availableToNewTeams == null ? cap().unlimited : o.availableToNewTeams === 1 ? cap().onlyOne : o.availableToNewTeams + ' ' + cap().available }}</span><h3>{{ o.name }}</h3>
        @if(categoryDetails(o);as details){<p>{{ details }}</p>}
        @if(categoryConditions(o.conditions,i.language()==='da');as text){<p><strong>{{ text }}</strong></p>}<div class="fee"><strong class="price money">{{ unitPrice(o,i.locale()) }}</strong></div>
        @if(o.squadLimit){<p>{{ i.language()==='da'?'Maks. spillere pr. hold':'Maximum squad size' }} · {{ o.squadLimit }}</p>}
        <div class="occupancy">
          @if(o.capacity !== null){
            <span>{{ (o.occupied ?? 0) + (o.reserved ?? 0) }} {{ cap().of }} {{ o.capacity }} {{ o.capacity === 1 ? cap().usedOne : cap().used }}</span>
            @if(o.capacity > 0){<progress [attr.aria-label]="cap().occupied" [value]="(o.occupied ?? 0) + (o.reserved ?? 0)" [max]="o.capacity"></progress>}
            @if(o.availability !== 'Open'){<small>{{ o.availableToNewTeams ?? 0 }} {{ o.availableToNewTeams===1?cap().availableOne:cap().available }}</small>}
            @if((o.remaining ?? 0) > (o.availableToNewTeams ?? 0)){<small>{{ cap().queueFirst }}</small>}
          } @else {<span>{{ o.occupied ?? 0 }} {{ o.occupied===1?cap().usedOne:cap().used }}</span>}
          @if(o.reserved){<small>{{ o.reserved }} {{ cap().reserved }}</small>}
        </div><dl>
        @if(o.opensUtc){<dt>{{ c().opensUtc }}</dt><dd>{{ o.opensUtc | date:'d MMM y, HH:mm':undefined:i.locale() }}</dd>}
        @if(o.closesUtc){<dt>{{ c().closesUtc }}</dt><dd>{{ o.closesUtc | date:'d MMM y, HH:mm':undefined:i.locale() }}</dd>}</dl>
        @if(l.registrationEnabled && (o.availability === 'Open' || o.canWait)){
          <a class="action" [class.primary]="!o.canWait" [class.wait-action]="o.canWait" [routerLink]="['/',l.slug,'registration']" [queryParams]="{category:o.id}">{{ o.canWait ? cap().join : registration().action }}</a>
        } @else if(l.registrationEnabled && o.availability !== 'Open'){<p class="note">{{ o.availability === 'Full' ? registration().fullyBooked : registration()[o.availability] }}</p>}
        @if(o.competitionSlug && o.competitionSlug !== l.slug){<a [routerLink]="['/',o.competitionSlug]">{{ c().sports }} ↗</a>}</article>}</div>
      @if(!l.registrationEnabled){<p class="note">{{ c().future }}</p>}
    </section>
  }
  } @else {
    <h2>{{ i.language()==='da'?'Praktisk information':'Practical information' }}</h2>
    @if (l.venue || l.address || l.locationUrl || fallback()) {
      <p class="venue-address">
        @if (l.venue && l.address && l.venue!==l.address) {<strong>{{ l.venue }}</strong>}
        @if (l.locationUrl) {<a [href]="l.locationUrl" target="_blank" rel="noopener noreferrer">{{ l.address || l.venue || directions() }} ↗</a>}
        @else { {{ l.address || l.venue || fallback() }} }
      </p>
    }
  }
  @if(!compact()){
  @let rulesContent=rules() || l.rules;
  @let parkingContent=parking() || l.parking;
  @if(l.practical || rulesContent || parkingContent || l.parkingMap){
    <section class="practical">@if (!practicalOnly()) {<h2>{{ i.language()==='da'?'Praktisk information':'Practical information' }}</h2>}
      @if(l.practical){<p class="prose">{{ l.practical }}</p>}
      @if(rulesContent){<h3>{{ i.t().setup.rulesContent }}</h3><div class="rules-content" [innerHTML]="rulesContent"></div>}
      @if(parkingContent || l.parkingMap){<h3>{{ i.t().setup.parkingContent }}</h3>
        @if(parkingContent){<div class="rules-content" [innerHTML]="parkingContent"></div>}
        @if(l.parkingMap){<a [href]="l.parkingMap.startsWith('/uploads/') ? base+l.parkingMap : l.parkingMap" target="_blank" rel="noopener noreferrer">
          {{ i.language()==='da'?'Åbn parkeringskort':'Open parking map' }} ↗</a>}}
    </section>}
  @if(l.showVenueMap && l.mapLocation){<section class="location">
    <h2>{{ i.language()==='da'?'Spillested':'Venue location' }}</h2>
    <app-location-map [location]="l.mapLocation" />
  </section>}
  @if(l.contacts.length){<section class="contact" [tournamentContacts]="l.contacts"></section>}
  }
 `,
 changeDetection: ChangeDetectionStrategy.Eager,
 styles:`.event{display:grid;overflow:hidden;margin:1rem 0 2rem}.event>div{padding:clamp(1.25rem,4vw,3rem)}.event:has(img){grid-template-columns:minmax(0,1.3fr) minmax(0,1fr);align-items:center}.event img{min-width:0;max-width:100%;grid-column:2;grid-row:1;width:100%;height:100%;max-height:16rem;object-fit:cover}.event>div{grid-column:1;grid-row:1;min-width:0;container-type:inline-size}
 @media(max-width:640px){.event:has(img){grid-template-columns:minmax(0,1fr)}.event img{grid-column:1;grid-row:1;max-height:9.5rem}.event:has(img)>div{grid-row:2}}
 .fee{display:grid;gap:.2rem;margin:.75rem 0}.fee small{color:var(--text-muted)}.entries{margin-block:2rem}.options article{border-top:3px solid var(--accent);display:flex;flex-direction:column;align-items:flex-start}
 .options dl{flex:1}.options .action{width:100%;text-align:center;justify-content:center}.wait-action{background:var(--solid);color:var(--on-solid)}
 .occupancy{display:grid;gap:.3rem;width:100%;font-size:.92rem}.occupancy progress{width:100%;height:.5rem;accent-color:var(--accent)}
 .availability[data-state="Limited"]{background:var(--warning-fill);color:var(--warning)}.availability[data-state="Full"]{background:var(--danger-fill);color:var(--danger)}
 article:has([data-state="Limited"]) progress{accent-color:var(--warning)}article:has([data-state="Full"]) progress{accent-color:var(--danger)}

 .date{font-weight:700;color:var(--highlight)}.event .prose{color:var(--muted-on-forest)}h1{font-size:clamp(1.7rem,10cqi,3.8rem);overflow-wrap:break-word;text-wrap:balance;line-height:1.02;letter-spacing:-.05em;margin:.4rem 0}.lead{font-size:1.2rem}.prose{white-space:pre-line;max-width:70ch}
 .options{display:grid;grid-template-columns:repeat(auto-fill,minmax(min(100%,16rem),1fr));gap:.9rem}.options h3{font-size:1.35rem;margin:.9rem 0 .4rem}.price{font-size:1.45rem}
 .venue-address a,.practical a,.options a{display:inline-block;min-height:1.75rem}.venue-address strong{margin-inline-end:.4rem}.practical{margin-block:1.5rem}.practical h3{margin:.85rem 0 .25rem}.practical h2{margin-bottom:.55rem}
 .location{margin-block:1.5rem;padding-block:1rem;border-block:1px solid var(--surface-line)}.location h2,.location p{margin:0 0 .65rem}.options article{max-width:22rem;width:100%;box-sizing:border-box}
 dl{font-size:.89rem}dt,.note{color:var(--text-muted)}dd{margin:0 0 .5rem}.note{max-width:75ch}`
})
export class ListingDetail {
  readonly unitPrice=unitPrice;
 readonly compact=input(false); readonly practicalOnly=input(false); readonly fallback=input<string|null>();
 readonly rules=input<string|null>(); readonly parking=input<string|null>();
 readonly listing=input.required<Listing>(); readonly i=inject(I18nService); readonly c=computed(()=>this.i.t().commercial);
 readonly cap=computed(()=>capacityText[this.i.language()]);
 readonly registration=computed(()=>registrationText[this.i.language()]);
 readonly price=price; readonly base=environment.apiBaseUrl; readonly dates = dateRange;
 directions(){return this.i.language()==='da'?'Få rutevejledning':'Get directions';}
 readonly conditions=listingConditions;
 readonly categoryConditions=conditionText;
 categoryDetails(o:Offering){const words=o.name.toLocaleLowerCase().split(/[^\p{L}\p{N}]+/u); return [...new Set([o.age,o.playingFormat,o.level])].filter(v=>v && !words.includes(v.toLocaleLowerCase())).join(' · ');}
}
