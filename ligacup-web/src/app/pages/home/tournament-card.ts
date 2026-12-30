import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { listingConditions } from '../../core/playing-conditions';
import { Listing, dateRange, offeringSummary } from '../../core/commercial';
import { I18nService } from '../../core/i18n/i18n.service';
import { environment } from '../../../environments/environment';

@Component({
  selector: 'app-tournament-card',
  imports: [RouterLink],
  template: `
    @let event = listing();
    <article class="listing" [class.results-only]="event.resultsOnly">
      <div class="cover">@if(event.coverUrl){<img [src]="base + event.coverUrl" alt="" loading="lazy">}
        @else {<div class="pitch-art"></div>}</div>
      <div class="body">
        <div class="date">@if (dates()) { <time [attr.datetime]="event.tournamentDateUtc">{{ dates() }}</time> }</div>
        <h3><a [routerLink]="['/',event.slug]">{{ event.title }}</a></h3>
        <div class="venue">@if(event.venue){<p>{{ event.venue }}</p>}
        @if(showDistance() && distance()!==null){
          <strong class="distance">{{distanceText()}}</strong>
        }
        </div>
        <div class="information">
        @if(relevant()){<p class="sports-meta">{{i18n.language()==='da'?'Matchende rækker':'Matching categories'}} · {{relevant()}}</p>}
        @if(conditions()){<strong class="sports-meta">{{ conditions() }}</strong>}
        @if(event.resultsOnly){
          <p class="sports-meta">{{ t().format[event.format] }} @if(event.teamCount !== null){ · {{ event.teamCount }} {{ c().publicTeams }} }</p>
        } @else {
          @if(event.summary){<p class="summary">{{ event.summary }}</p>}
          <div class="tags">@for(label of labels().slice(0,6);track label){<span>{{ label }}</span>} @if(labels().length > 6){<span>+{{ labels().length - 6 }}</span>}</div>
          @if(squad()){<small>{{ i18n.language()==='da'?'Maks. spillere pr. hold':'Maximum squad size' }} · {{ squad() }}</small>}
        }
        </div>
        @if(event.resultsOnly){
          <strong class="status">{{ earlierActive() ? c().pastActive : t().tournamentStatus[event.status] }}</strong>
        } @else {
          <div class="terms">
            <span class="availability" [attr.data-state]="summary().state">{{ status() }}</span>
            <strong [class.money]="summary().price !== c().categoryPrices">{{ summary().price }}</strong>
          </div>
        }
        <a class="detail" [routerLink]="['/',event.slug]">{{ event.resultsOnly ? c().results : c().view }} <span aria-hidden="true">→</span></a>
      </div>
    </article>`,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host,.listing,.body {display:grid;grid-template-rows:subgrid;grid-row:span 7;row-gap:0;min-width:0}
    :host {width:100%;max-width:27rem}
    .listing {box-shadow:var(--shadow);background:var(--surface);color:var(--text);border:1px solid var(--surface-line);border-radius:var(--radius);overflow:hidden}
    .listing:is(:hover,:focus-within) {border-color:var(--accent)}
    .cover {position:relative;aspect-ratio:2.35;width:100%;background:var(--brand-gradient);overflow:hidden}
    .cover img {width:100%;height:100%;object-fit:cover}
    .cover .pitch-art {--pitch-rotation:72deg;--pitch-scale:2;--pitch-opacity:.55}
    .body {grid-row:span 6;row-gap:.55rem;padding:1rem 1.15rem .55rem;overflow-wrap:anywhere}
    .information,.venue{display:flex;flex-direction:column;gap:.4rem}
    .distance{margin-top:auto}
    h3,p {margin:0} h3 {font:750 1.5rem/1.12 var(--display);overflow-wrap:break-word}
    h3 a {color:var(--forest);text-decoration:none} h3 a:hover {text-decoration:underline}
    time,.status,.detail {font-weight:750;color:var(--accent)} time,.sports-meta,.status {font-size:.85rem}
    .distance {font-size:.9rem;color:var(--forest)}
    .summary {display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;color:var(--text-muted)}
    .tags,.terms {display:flex;flex-wrap:wrap;align-items:center;gap:.35rem}.tags:empty{display:none}
    .tags span {background:var(--surface-raised);border:1px solid var(--surface-line);padding:.12rem .45rem;border-radius:.3rem;font-size:.8rem}
    .terms strong {color:var(--forest)}
    .terms {justify-content:space-between;align-content:end;padding-block:.4rem}
    .terms .money{white-space:normal}
    .detail {display:flex;align-items:center;justify-content:space-between;min-height:44px;border-top:1px solid var(--surface-line)}
  `
})
export class TournamentCard {
  readonly listing = input.required<Listing>();
  readonly i18n = inject(I18nService);
  readonly t = this.i18n.t;
  readonly c = computed(() => this.t().commercial);
  readonly base = environment.apiBaseUrl;
  readonly distance=input<number|null>(null);
  readonly showDistance=input(false);
  readonly matches=input<number[]>([]);
  readonly relevant=computed(()=>this.matches().map(id=>this.listing().offerings.find(o=>o.id===id)?.name).filter(Boolean).join(' · '));
  readonly distanceText=computed(()=>{
    const km=this.distance(),da=this.i18n.language()==='da';
    if(km===null)return '';
    return new Intl.NumberFormat(this.i18n.locale(),{maximumFractionDigits:1}).format(km)+(da?' km i luftlinje':' km straight-line');
  });
  readonly dates = computed(() => dateRange(this.listing(), this.i18n.locale()));
  readonly conditions = computed(() => listingConditions(this.listing(), this.i18n.language() === 'da'));
  readonly labels = computed(() => {
    const offers = this.listing().offerings;
    const formats = new Set(offers.map(o => o.playingFormat));
    const showFormats = !this.conditions() || formats.size > 1;
    return [...new Set([...offers.map(o => o.age), ...(showFormats ? formats : [])].filter(Boolean))];
  });
  squad(){const limits=new Set(this.listing().offerings.map(o=>o.squadLimit));return limits.size===1?[...limits][0]:null;}
  status(){
    const state=this.summary().state, da=this.i18n.language()==='da';
    if(state==='Unavailable' && !this.listing().registrationEnabled)return da?'Onlinetilmelding ikke tilgængelig':'Online registration unavailable';
    if(state==='Full' && this.listing().offerings.some(o=>o.canWait))return da?'Venteliste åben':'Waiting list open';
    return this.c()[state];
  }
  readonly summary = computed(() => offeringSummary(this.listing().offerings, this.i18n.locale(), this.c()));
  readonly earlierActive = computed(() => this.listing().status === 'InProgress' &&
    Date.parse(this.listing().endsUtc || this.listing().tournamentDateUtc || '') < new Date().setHours(0,0,0,0));
}
