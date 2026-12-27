import { Component, inject, input, output, signal } from '@angular/core';
import { Api } from './api';

interface Option { code: string; name: string; activeIngredient?: string }

/** Ô tìm rồi chọn từ danh mục trên máy chủ, dùng được hoàn toàn bằng bàn phím. */
@Component({
  selector: 'app-picker',
  template: `
    <input type="search" role="combobox" autocomplete="off" aria-autocomplete="list" [attr.aria-expanded]="options().length > 0" [attr.aria-label]="label()"
      [placeholder]="label()" [value]="text()" (input)="search($any($event.target).value)" (keydown)="key($event)" (blur)="close()" />
    @if (options().length) {
      <ul role="listbox">
        @for (o of options(); track o.code; let i = $index) {
          <li role="option" [attr.aria-selected]="i === active()" (mousedown)="$event.preventDefault(); choose(o)">
            <b>{{ o.code }}</b><span>{{ o.name }}@if (o.activeIngredient) { <small>{{ o.activeIngredient }}</small> }</span>
          </li>
        }
      </ul>
    } @else if (empty()) { <ul><li class="none">Không tìm thấy "{{ text() }}"</li></ul> }
  `,
  styles: `
    :host { position: relative; display: block }
    ul { position: absolute; z-index: 5; inset-inline: 0; top: calc(100% + 4px); margin: 0; padding: 4px; list-style: none; max-height: 280px; overflow: auto;
      background: var(--surface); border: 1px solid var(--line); border-radius: 8px; box-shadow: 0 8px 24px rgb(16 42 46 / .16) }
    li { display: flex; gap: 12px; padding: 8px 10px; border-radius: 6px; cursor: pointer }
    li b { flex: 0 0 72px; font-variant-numeric: tabular-nums }
    li small { display: block; color: var(--muted) }
    li:hover, li[aria-selected=true] { background: var(--accent-soft) }
    li.none { color: var(--muted); cursor: default }
  `,
})
export class Picker {
  private api = inject(Api);
  readonly path = input.required<string>();
  readonly label = input.required<string>();
  readonly picked = output<any>();
  protected readonly text = signal('');
  protected readonly options = signal<Option[]>([]);
  protected readonly active = signal(0);
  protected readonly empty = signal(false);
  private timer?: ReturnType<typeof setTimeout>;

  protected search(value: string) {
    this.text.set(value);
    clearTimeout(this.timer);
    if (!value.trim()) return this.close();
    this.timer = setTimeout(async () => {
      const found = await this.api.get<Option[]>(this.path(), { search: value }).catch(() => []);
      if (this.text() !== value) return;
      this.options.set(found);
      this.empty.set(!found.length);
      this.active.set(0);
    }, 200);
  }
  protected key(e: KeyboardEvent) {
    const n = this.options().length;
    if (e.key === 'Escape') this.close();
    if (e.key === 'Enter') e.preventDefault();
    if (!n) return;
    if (e.key === 'ArrowDown' || e.key === 'ArrowUp') {
      e.preventDefault();
      this.active.update(i => (i + (e.key === 'ArrowDown' ? 1 : n - 1)) % n);
    }
    if (e.key === 'Enter') this.choose(this.options()[this.active()]);
  }
  protected choose(o: Option) {
    this.picked.emit(o);
    this.text.set('');
    this.close();
  }
  protected close() {
    clearTimeout(this.timer);
    this.options.set([]);
    this.empty.set(false);
  }
}
