import { Component, inject, input, signal, ChangeDetectionStrategy } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';
import { GroupTable } from '../core/models';

@Component({
  selector: 'app-standings-table',
  template: `
    <div class="card stack" [class.expanded]="expanded()">
      <h3>{{ heading() }}</h3>
      <button class="toggle" [attr.aria-expanded]="expanded()" (click)="expanded.set(!expanded())">
        {{ expanded() ? (i.language()==='da' ? 'Vis færre tal' : 'Fewer statistics') : (i.language()==='da' ? 'Alle tal' : 'All statistics') }}
      </button>
      <small class="scroll-hint">{{ t().commercial.scrollStats }} <span aria-hidden="true">↔</span></small>
      <div class="scroll-x" tabindex="0" role="region" [attr.aria-label]="heading()"><table>
        <thead>
          <tr>
            <th class="numeric pos">{{ t().table.position }}</th>
            <th>{{ t().table.team }}</th>
            <th class="numeric" [title]="t().table.pointsFull">{{ t().table.points }}</th>
            <th class="numeric" [title]="t().table.playedFull">{{ t().table.played }}</th>
            <th class="numeric" [title]="t().table.wonFull">{{ t().table.won }}</th>
            <th class="numeric" [title]="t().table.drawnFull">{{ t().table.drawn }}</th>
            <th class="numeric" [title]="t().table.lostFull">{{ t().table.lost }}</th>
            <th class="numeric" [title]="t().table.goalsForFull">{{ t().table.goalsFor }}</th>
            <th class="numeric" [title]="t().table.goalsAgainstFull">
              {{ t().table.goalsAgainst }}
            </th>
            <th class="numeric" [title]="t().table.goalDifferenceFull">
              {{ t().table.goalDifference }}
            </th>
            <th>{{ t().table.form }}</th>
          </tr>
        </thead>
        <tbody>
          @for (row of table().rows; track row.teamId) {
            <tr [class.follow]="row.teamId === team()">
              <td class="numeric position pos">{{ row.position }}</td>
              <td class="team">
                <span class="team-name">{{ row.teamName }}</span>
              </td>
              <td class="numeric points">{{ row.points }}</td>
              <td class="numeric">{{ row.played }}</td>
              <td class="numeric">{{ row.won }}</td>
              <td class="numeric">{{ row.drawn }}</td>
              <td class="numeric">{{ row.lost }}</td>
              <td class="numeric">{{ row.goalsFor }}</td>
              <td class="numeric">{{ row.goalsAgainst }}</td>
              <td class="numeric">{{ row.goalDifference > 0 ? '+' : '' }}{{ row.goalDifference }}</td>
              <td>
                <span class="form">
                  @for (result of row.form; track $index) {
                    <span class="pip" [class]="result.toLowerCase()">{{ result === 'W' ? t().table.won : result === 'D' ? t().table.drawn : result === 'L' ? t().table.lost : result }}</span>
                  }
                </span>
              </td>
            </tr>
          } @empty {
            <tr>
              <td colspan="11" class="muted">{{ t().table.empty }}</td>
            </tr>
          }
        </tbody>
      </table></div>
    </div>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styles: `
    :host { display: block; min-width: 0; }
    h3 { margin: 0; }
    .scroll-x { padding-bottom: .35rem; }
    .toggle,.scroll-hint { display:none; color:var(--text-muted); }
    table { font-size:.9rem; }
    .card { container-type:inline-size; }
    @container (max-width:39rem) {
      .toggle{display:block;justify-self:start}
      .expanded .scroll-hint {display:block}
      .card:not(.expanded) table{min-width:0;table-layout:auto}
      .card:not(.expanded) tr>:is(:nth-child(n+5):nth-child(-n+9),:last-child){display:none}
      .card:not(.expanded) tr>*{position:static;width:auto;min-width:0;padding:.6rem .25rem;box-shadow:none}
      .card:not(.expanded) tr>:nth-child(2){overflow-wrap:anywhere}
      .card:not(.expanded) tr>:nth-child(3){text-align:right;color:var(--text)}
      .card:not(.expanded) th:first-child{width:1.6rem}
      table {min-width:40rem;border-collapse:separate;border-spacing:0;table-layout:fixed}
      th:first-child {width:2.6rem}
      th:nth-child(2) {width:9.5rem}
      th:nth-child(3){width:2.8rem}
      tr>:nth-child(2),tr>:nth-child(3){position:sticky;z-index:1;left:0;background:var(--surface);text-align:left}
      tr>:nth-child(3){left:9.5rem;text-align:center;box-shadow:2px 0 0 var(--surface-line)}
      tr>:nth-child(2){overflow-wrap:break-word;white-space:normal}
      .scroll-x {overscroll-behavior-x:contain;scrollbar-width:thin}
    }
    th, td { padding: .65rem .45rem; }
    .team { min-width: 7.5rem; white-space: normal; font-weight: 600; }
    .points { font-weight: 800; }
    .form { display: inline-flex; gap: .2rem; }
    .pip { min-width: 1.1rem; text-align: center; border-radius: 3px; background: var(--surface-raised); }
    .pip.w { color:var(--success); background: var(--success-fill); } .pip.l { color: var(--danger); background: var(--danger-fill); }
    .card .follow td{background:var(--selected)}
  `,
})
export class StandingsTable {
  readonly table = input.required<GroupTable>();
  protected heading() { return this.table().groupId === null ? this.t().brand.standings : this.table().groupName; }
  readonly team = input(0);
  protected readonly expanded = signal(false);
  protected readonly i = inject(I18nService);
  protected readonly t = this.i.t;
}
