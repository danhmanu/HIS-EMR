import { describe, expect, it, vi } from 'vitest';
import { VnDatePipe, VnTimePipe, age, today } from './format';

describe('format', () => {
  it('dùng ngày Việt Nam khi UTC còn là hôm trước', () => {
    vi.useFakeTimers({ now: new Date('2026-12-27T18:00:00Z') });
    expect(today()).toBe('2026-12-28');
    expect(age('2026-10-28')).toBe('2 tháng');
    expect(age('2020-12-29')).toBe('71 tháng');
    expect(age('2020-12-28')).toBe('6 tuổi');
    expect(age('1980-12-29')).toBe('45 tuổi');
    vi.useRealTimers();
  });
  it('đổi giờ UTC sang giờ Việt Nam, giữ nguyên ngày thuần', () => {
    expect(new VnTimePipe().transform('2026-12-27T18:05:00Z')).toContain('01:05');
    expect(new VnDatePipe().transform('2026-01-05')).toBe('05/01/2026');
  });
});
