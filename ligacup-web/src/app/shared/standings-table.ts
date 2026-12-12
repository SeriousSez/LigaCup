import { Component, inject, input } from '@angular/core';
import { I18nService } from '../core/i18n/i18n.service';
import { GroupTable } from '../core/models';

@Component({
  selector: 'app-standings-table',
  template: `
    <div class="card stack">
      <h3>{{ table().groupName }}</h3>
      <div class="scroll-x" tabindex="0" role="region" [attr.aria-label]="table().groupName"><table>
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
            <tr [class.qualifying]="row.isQualifying">
              <td class="numeric position pos">@if (row.isQualifying) { <span [title]="t().table.qualifying" class="qualified"><span aria-hidden="true">▴</span><span class="sr-only">{{ t().table.qualifying }}</span></span> } {{ row.position }}</td>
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
  styles: `
    :host { display: block; min-width: 0; }
    h3 { margin: 0; }
    .scroll-x { padding-bottom: .35rem; }
    table { font-size: .9rem; }
    th, td { padding: .65rem .45rem; }
    .team { min-width: 7.5rem; white-space: normal; font-weight: 600; }
    .points { font-weight: 800; }
    .form { display: inline-flex; gap: .2rem; }
    .pip { min-width: 1.1rem; text-align: center; border-radius: 3px; background: var(--surface-raised); }
    .pip.w { background: #e0efd3; } .pip.l { color: var(--danger); background: #fae7e6; }
    .qualified { color: #806600; } .qualifying .position { font-weight: 700; }
  `,
})
export class StandingsTable {
  readonly table = input.required<GroupTable>();
  protected readonly t = inject(I18nService).t;
}
