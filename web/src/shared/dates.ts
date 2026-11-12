import dayjs, { type Dayjs } from 'dayjs';
import timezone from 'dayjs/plugin/timezone';
import utc from 'dayjs/plugin/utc';
import 'dayjs/locale/vi';

dayjs.extend(utc);
dayjs.extend(timezone);
dayjs.locale('vi');

/** Múi giờ hiển thị của hệ thống (frontend-react.instructions.md). */
export const APP_TZ = 'Asia/Ho_Chi_Minh';

/** Thời điểm (ISO 8601 có offset) → "dd/MM/yyyy HH:mm" theo giờ Việt Nam. */
export function formatDateTime(value: string | null | undefined): string {
  return value ? dayjs(value).tz(APP_TZ).format('DD/MM/YYYY HH:mm') : '';
}

/** Ngày thuần (yyyy-MM-dd, DateOnly) → "dd/MM/yyyy" – không đổi múi giờ. */
export function formatDate(value: string | null | undefined): string {
  return value ? dayjs(value).format('DD/MM/YYYY') : '';
}

/** Dayjs từ DatePicker → DateOnly "yyyy-MM-dd". */
export function toDateOnly(value: Dayjs | null | undefined): string | null {
  return value ? value.format('YYYY-MM-DD') : null;
}

/** DateOnly → Dayjs cho DatePicker. */
export function fromDateOnly(value: string | null | undefined): Dayjs | null {
  return value ? dayjs(value) : null;
}

/** Thời điểm theo giờ Việt Nam → ISO 8601 kèm offset (+07:00) để gửi API. */
export function toIsoOffset(value: Dayjs | null | undefined): string | null {
  return value ? dayjs.tz(value.format('YYYY-MM-DDTHH:mm:ss'), APP_TZ).format() : null;
}

/** Hôm nay theo giờ Việt Nam dạng DateOnly. */
export function todayDateOnly(): string {
  return dayjs().tz(APP_TZ).format('YYYY-MM-DD');
}

export { dayjs };
