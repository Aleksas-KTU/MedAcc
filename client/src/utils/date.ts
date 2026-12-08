function pad2(n: number): string {
  return String(n).padStart(2, '0');
}

/**
 * Formats an ISO date/datetime string as ISO 8601 date (YYYY-MM-DD).
 */
export function formatIsoDate(iso?: string | null): string {
  if (!iso) return '';
  if (/^\d{4}-\d{2}-\d{2}/.test(iso)) {
    return iso.slice(0, 10);
  }
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso;
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}`;
}

/**
 * Formats an ISO datetime string using ISO 8601 ordering (YYYY-MM-DD HH:mm).
 */
export function formatIsoDateTime(iso?: string | null): string {
  if (!iso) return '';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) {
    return iso.replace('T', ' ').slice(0, 16);
  }
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())} ${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
}

/**
 * Formats an ISO string for <input type="date"> (YYYY-MM-DD).
 */
export function toDateInputValue(iso?: string | null): string {
  return formatIsoDate(iso);
}

/**
 * Formats an ISO string for <input type="datetime-local"> (YYYY-MM-DDTHH:mm).
 */
export function toDateTimeLocal(iso?: string | null): string {
  if (!iso) return `${formatIsoDate(new Date().toISOString())}T08:00`;
  if (/^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(iso) && !iso.endsWith('Z') && !/[+-]\d{2}:?\d{2}$/.test(iso)) {
    return iso.slice(0, 16);
  }
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return iso.slice(0, 16);
  return `${d.getFullYear()}-${pad2(d.getMonth() + 1)}-${pad2(d.getDate())}T${pad2(d.getHours())}:${pad2(d.getMinutes())}`;
}

/**
 * Splits an ISO datetime string into separate ISO date (YYYY-MM-DD) and 24-hour time (HH:mm) parts.
 */
export function splitIsoDateTime(iso?: string | null): { date: string; time: string } {
  const local = toDateTimeLocal(iso);
  const [datePart, timePart] = local.split('T');
  return {
    date: datePart || formatIsoDate(new Date().toISOString()),
    time: (timePart || '08:00').slice(0, 5),
  };
}

/**
 * Validates an ISO 8601 calendar date string (YYYY-MM-DD).
 */
export function isValidIsoDate(value: string): boolean {
  if (!/^\d{4}-\d{2}-\d{2}$/.test(value)) return false;
  const [y, m, d] = value.split('-').map(Number);
  const parsed = new Date(Date.UTC(y, m - 1, d));
  return (
    parsed.getUTCFullYear() === y &&
    parsed.getUTCMonth() === m - 1 &&
    parsed.getUTCDate() === d
  );
}

/**
 * Validates a 24-hour clock time string (HH:mm).
 */
export function isValidIsoTime24(value: string): boolean {
  return /^([01]\d|2[0-3]):[0-5]\d$/.test(value);
}
