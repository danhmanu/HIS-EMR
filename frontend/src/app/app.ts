import { Component, ElementRef, effect, inject, signal, viewChild } from '@angular/core';
import { RouterOutlet } from '@angular/router';
import { Ui } from './core/api';

@Component({
  selector: 'app-root',
  imports: [RouterOutlet],
  template: `
    <router-outlet />
    <div class="toasts" role="status" aria-live="polite">
      @for (t of ui.toasts(); track t.id) {
        <div class="toast" [class.error]="t.error"><span>{{ t.text }}</span><button type="button" aria-label="Đóng thông báo" (click)="ui.dismiss(t.id)">×</button></div>
      }
    </div>
    <dialog #dialog (cancel)="$event.preventDefault(); ui.reply(null)">
      @if (ui.question(); as q) {
        <form (submit)="$event.preventDefault(); ui.reply(text())">
          <h2>{{ q.title }}</h2>
          @if (q.text) { <p>{{ q.text }}</p> }
          @if (q.input) { <label>{{ q.input }}<input required [value]="text()" (input)="text.set($any($event.target).value)" /></label> }
          <div class="actions">
            <button type="button" (click)="ui.reply(null)">Quay lại</button>
            <button type="submit" class="primary" [class.danger]="q.danger">{{ q.action }}</button>
          </div>
        </form>
      }
    </dialog>
  `,
})
export class App {
  protected readonly ui = inject(Ui);
  protected readonly text = signal('');
  private readonly dialog = viewChild.required<ElementRef<HTMLDialogElement>>('dialog');

  constructor() {
    effect(() => {
      const el = this.dialog().nativeElement;
      if (this.ui.question()) {
        this.text.set('');
        if (!el.open) el.showModal();
      } else if (el.open) el.close();
    });
  }
}
