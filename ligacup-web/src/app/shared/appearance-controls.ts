import { Component, computed, inject, input } from '@angular/core';
import { FontAwesomeModule } from '@fortawesome/angular-fontawesome';
import { faCheck, faDesktop, faMoon, faSun } from '@fortawesome/free-solid-svg-icons';
import { Appearance, modes, themes, type Preferences } from '../core/appearance';
import { AuthService } from '../core/auth.service';
import { I18nService } from '../core/i18n/i18n.service';

@Component({
  selector: 'app-appearance-controls',
  imports: [FontAwesomeModule],
  templateUrl: './appearance-controls.html',
  styleUrl: './appearance-controls.scss',
  host: { '[class.quick]': 'quick()' }
})
export class AppearanceControls {
  readonly quick = input(false);
  protected readonly appearance = inject(Appearance);
  protected readonly auth = inject(AuthService);
  private readonly i18n = inject(I18nService);
  protected readonly da = computed(() => this.i18n.language() === 'da');
  protected readonly modes = modes;
  protected readonly icons = [faDesktop, faSun, faMoon];
  protected readonly check = faCheck;
  protected readonly names = themes;
  protected readonly themes = Object.keys(themes) as Preferences['theme'][];
}
