import { Component, input, output, ChangeDetectionStrategy } from '@angular/core';

export interface WizardStep {
  title: string;
  done: boolean;
  canNavigate: boolean;
}

@Component({
  selector: 'app-wizard-steps',
  template: `
    <nav class="steps" [attr.aria-label]="label()"><ol>
      @for (step of steps(); track $index; let number = $index) {
        <li [class.done]="step.done" [class.current]="current() === number + 1">
          <button type="button" [disabled]="!step.canNavigate"
            [attr.aria-current]="current() === number + 1 ? 'step' : null"
            [attr.aria-label]="(number + 1) + ' · ' + step.title + (step.done ? ' · ' + completeLabel() : '')"
            (click)="selected.emit(number + 1)">
            <span class="marker" aria-hidden="true">{{ step.done ? '✓' : number + 1 }}</span>
            <span>{{ step.title }}</span>
          </button>
        </li>
      }
    </ol></nav>
  `,
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './wizard-steps.scss',
})
export class WizardSteps {
  readonly steps = input.required<WizardStep[]>();
  readonly current = input.required<number>();
  readonly label = input.required<string>();
  readonly completeLabel = input.required<string>();
  readonly selected = output<number>();
}
