import { DatePipe } from '@angular/common';
import { Component, computed, inject, ChangeDetectionStrategy } from '@angular/core';
import { RouterLink } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { I18nService } from '../../core/i18n/i18n.service';
import { OrganizationTournaments } from './organization-tournaments';

@Component({
  selector: 'app-admin-home', providers: [OrganizationTournaments], imports: [RouterLink, DatePipe],
  changeDetection: ChangeDetectionStrategy.Eager,
  template: `
    <header data-guide-target="workspace-home" class="page-head"><div><small>{{ auth.organization()?.name }}</small><h1>{{ t().workspace.overview }}</h1></div>
      @if (auth.canCreateTournament()) { <a class="action primary" routerLink="/admin/org/create">+ {{ t().workspace.create }}</a> }
    </header>
    @if (!auth.organization()) {
      <p class="panel">{{ auth.organizations().length ? t().organization.select : t().organization.noMembership }}</p>
    } @else if (source.result(); as result) {
      @if (result.failed) { <p role="alert">{{ t().organization.listFailed }} <button class="outlined" (click)="source.refresh.next()">{{ t().brand.retry }}</button></p> }
      @else {
        <dl class="metric-strip">
          <div><dt>{{ t().workspace.all }}</dt><dd>{{ result.cups.length }}</dd></div>
          <div><dt>{{ t().tournamentStatus.InProgress }}</dt><dd>{{ active().length }}</dd></div>
          <div><dt>{{ t().tournamentStatus.Completed }}</dt><dd>{{ completed() }}</dd></div>
        </dl>
        @for (section of [{title:t().workspace.active, cups:active(), empty:t().workspace.noActive}, {title:t().workspace.upcoming,cups:upcoming(),empty:t().brand.noUpcoming}]; track $index) {
          <section class="panel"><h2>{{ section.title }}</h2>
            @for (cup of section.cups.slice(0,5); track cup.id) {
              <div class="work-row"><a [routerLink]="auth.canEdit() ? ['/admin/tournaments',cup.slug] : ['/admin/org/preview',cup.slug]"><strong>{{ cup.name }}</strong></a>
                <span>{{ cup.location }}</span><time>{{ cup.tournamentDateUtc | date:'d MMM y':undefined:i18n.locale() }}</time><span class="badge">{{ t().tournamentStatus[cup.status] }}</span></div>
            } @empty { <p class="muted">{{ section.empty }}</p> }
          </section>
        }
        <a class="action secondary" routerLink="/admin/org/tournaments">{{ t().workspace.viewAll }} →</a>
      }
    } @else { <p role="status">{{ t().common.loading }}</p> }
  `,
})
export class AdminHome {
  protected readonly i18n = inject(I18nService);
  protected readonly t = this.i18n.t;
  protected readonly auth = inject(AuthService);
  protected readonly source = inject(OrganizationTournaments);
  protected readonly active = computed(() => this.source.result()?.cups.filter(c => c.status === 'InProgress') ?? []);
  protected readonly completed = computed(() => this.source.result()?.cups.filter(c => c.status === 'Completed').length ?? 0);
  protected readonly upcoming = computed(() => {
    const today = new Date().setHours(0,0,0,0);
    return (this.source.result()?.cups ?? []).filter(c => c.status === 'Draft' && c.tournamentDateUtc && Date.parse(c.tournamentDateUtc) >= today)
      .sort((a,b) => Date.parse(a.tournamentDateUtc!) - Date.parse(b.tournamentDateUtc!));
  });
}
