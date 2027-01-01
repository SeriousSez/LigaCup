import { DatePipe } from '@angular/common';
import { Component, computed, inject, input, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PRIVATE_PREVIEW } from '../core/public-page';
import { I18nService } from '../core/i18n/i18n.service';
import { MatchClockService } from '../core/match-clock.service';
import { Match, TournamentSummary } from '../core/models';

@Component({
  selector: 'app-match-card',
  imports: [DatePipe, RouterLink],
  template: `
    @let m = match();
    <a class="match" [class.playing]="playing()" [class.interval]="playing() && (m.status !== 'Live' || stale())"
       [class.selected]="selected()" [attr.data-match]="m.id"
       [routerLink]="[preview ? '/preview' : '/', tournament().slug, 'matches', m.id]"
       [queryParams]="returnId() ? {event: returnId(), view: returnView(), category: returnCategory()} : null">
      <div class="meta">
        @if (m.kickoffUtc) {
          <time>{{ m.kickoffUtc | date: (timeOnly() ? 'HH:mm' : 'd MMM HH:mm') : undefined : locale() }}</time>
          @if(m.scheduledEndUtc && !compact()) {<span>– {{ m.scheduledEndUtc | date:'HH:mm':undefined:locale() }}</span>}
        } @else if (featured()) {
          <strong>{{ i.language() === 'da' ? 'Tid afventer' : 'Time pending' }}</strong>
        }
        @if (m.pitchNumber || m.pitchLabel) {
          <strong>{{ t().matchCard.pitch }} {{ m.pitchLabel ?? m.pitchNumber }}</strong>
        } @else if (featured()) {
          <strong>{{ i.language() === 'da' ? 'Bane afventer' : 'Pitch pending' }}</strong>
        }
        <span class="status" [class.live]="m.status === 'Live' && !stale()">
          @if (playing() && stale()) { {{ i.language() === 'da' ? 'Afventer' : 'Pending' }} }
          @else if (m.status === 'HalfTime') { {{ clock.breakLabel(m,tournament()) }} }
          @else {
            {{ t().matchStatus[m.status] }}
            @if (playing() && tournament().trackMatchClock) { · {{ clock.label(m,tournament()) }} }
          }
        </span>
      </div>
      <div class="sides">
        <span [class.winner]="m.winnerTeamId && m.winnerTeamId === m.homeTeamId">
          {{ i.teamName(m.homeTeamName, m.homeTeamId) }}
        </span>
        @if (scored()) {<b class="score">{{ m.homeScore }}</b>}
        <span [class.winner]="m.winnerTeamId && m.winnerTeamId === m.awayTeamId">
          {{ i.teamName(m.awayTeamName, m.awayTeamId) }}
        </span>
        @if (scored()) {<b class="score">{{ m.awayScore }}</b>}
      </div>
      @if (m.homePenalties !== null && m.awayPenalties !== null) {
        <small>{{ t().matchCard.penalties }} {{ m.homePenalties }}–{{ m.awayPenalties }}</small>
      }
      <div class="sub">
        @if (category()) { {{ category() }} · }
        {{ m.groupName || (tournament().format === 'League' ? t().tournament.league : t().stage[m.stage]) }}
        @if (m.tie) { · {{ m.tie }} }
        @if (venue()) { · {{ venue() }} }
      </div>
      @if (!compact() && playing() && m.events.length) {
        @let e = m.events[m.events.length - 1];
        <small>{{ e.minute }}′ · {{ t().eventType[e.type] }} · {{ e.playerName || e.teamName }}</small>
      }
    </a>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host{display:block;min-width:0}
    .match{display:grid;align-content:start;gap:.45rem;height:100%;padding:.85rem 1rem;
      background:var(--surface);border:1px solid var(--surface-line);border-radius:var(--radius);
      color:var(--text);overflow-wrap:anywhere;font-variant-numeric:tabular-nums}
    .match:hover,.selected{border-color:var(--accent);text-decoration:none}
    .match:focus-visible{outline:3px solid var(--focus-ring);outline-offset:-3px}
    .playing{box-shadow:inset 4px 0 var(--live)}
    .interval{box-shadow:inset 4px 0 var(--warning)}
    .interval .status{color:var(--warning)}
    .selected{box-shadow:inset 4px 0 var(--accent)}
    .meta{display:flex;align-items:center;gap:.18rem;flex-wrap:wrap;font-size:.81rem;color:var(--text-muted)}
    time{font-weight:780;color:var(--text);font-size:.96rem}
    .meta strong{margin-inline:.35rem;background:var(--surface-raised);color:var(--text);border-radius:4px;padding:.1rem .38rem}
    .status{margin-left:auto;font-weight:650}
    .status.live{color:var(--live)}
    .status.live::before{content:'';display:inline-block;width:.5rem;height:.5rem;margin-right:.3rem;
      border-radius:50%;background:currentColor}
    .sides{display:grid;grid-template-columns:1fr auto;align-items:center;gap:.18rem .6rem;
      font-size:1.04rem;line-height:1.28;font-weight:570}
    .sides span{grid-column:1;min-width:0}
    .winner{color:var(--success);font-weight:820}
    .winner::before{content:'✓ ';font-weight:850}
    .score{font-size:1.28rem;text-align:right;font-weight:820}
    .sub,small{font-size:.81rem;color:var(--text-muted)}
  `
})
export class MatchCard {
  readonly preview = inject(PRIVATE_PREVIEW, {optional:true}) === true;
  readonly match = input.required<Match>();
  readonly tournament = input.required<TournamentSummary>();
  readonly timeOnly = input(false);
  readonly category = input('');
  readonly venue = input('');
  readonly compact = input(false);
  readonly featured = input(false);
  readonly selected = input(false);
  readonly stale = input(false);
  readonly returnView = input<string>();
  readonly returnCategory = input<number>();
  readonly returnId = input<number>();
  protected readonly i = inject(I18nService);
  protected readonly clock = inject(MatchClockService);
  protected readonly t = this.i.t;
  protected readonly locale = this.i.locale;
  protected readonly playing = computed(() => ['Live','Paused','HalfTime'].includes(this.match().status));
  protected readonly scored = computed(() => this.playing() || this.match().status === 'Finished'
    || !!this.match().homeScore || !!this.match().awayScore);
}
