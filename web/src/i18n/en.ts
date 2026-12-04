import { enA } from './en/a';
import { enB } from './en/b';
import { enC } from './en/c';
import { enD } from './en/d';
import type { Dict } from './types';

/** Từ điển tiếng Anh (ADR-0013) – cùng cấu trúc với vi.ts, chia 4 tệp theo nhóm khóa gốc; tsc kiểm đủ khóa và đúng tham số. */
export const en: Dict = {
  ...enA,
  ...enB,
  ...enC,
  ...enD,
  language: { label: 'Language', vi: 'Tiếng Việt', en: 'English', saving: 'Changing language…' },
  misc: {
    keepEmpty: '(leave empty to keep)',
    requiredWhenOwnerChanges: '(required when changing the owner)',
    minutes: (n) => `${n} min`,
    casesWaiting: (cases, minutes) => `${cases} case${cases === 1 ? '' : 's'} · ${minutes} min`,
    paused: (n) => `(paused ${n})`,
    pricePerMessage: (price) => `${price} VND/message`,
    price: (price) => `${price} VND`,
    rosterLoad: (shifts, nights, duties) => `${shifts} shifts · ${nights} nights · ${duties} on-call`,
    hours: (h) => `${h} h`,
    needsPermission: (type, permission) => `${type} (requires ${permission})`,
    commitRows: (label, rows) => `${label} ${rows} row${rows === 1 ? '' : 's'}?`,
    inPeriod: (label) => `${label} in period`,
    rangeTo: (label) => `${label} – to`,
    remaining: (text, n) => `${text} (${n} remaining)`,
    permissionsCount: (n, policy) => `${n} permission${n === 1 ? '' : 's'} · ${policy}`,
    cancelChanges: 'Cancel changes',
  },
};
