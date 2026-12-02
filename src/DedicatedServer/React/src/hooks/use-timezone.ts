import { useCallback, useState } from "react";
import { DEFAULT_TIMEZONE_OFFSET_MINUTES, TIMEZONE_OPTIONS } from "@/lib/dashboard";

const STORAGE_KEY = "goi.observation.timezoneOffsetMinutes";
const VALID_OFFSETS = new Set(TIMEZONE_OPTIONS.map((option) => option.offsetMinutes));

function readInitialOffset() {
  try {
    const raw = window.localStorage.getItem(STORAGE_KEY);
    if (raw === null) return DEFAULT_TIMEZONE_OFFSET_MINUTES;
    const parsed = Number(raw);
    return Number.isInteger(parsed) && VALID_OFFSETS.has(parsed)
      ? parsed
      : DEFAULT_TIMEZONE_OFFSET_MINUTES;
  } catch {
    return DEFAULT_TIMEZONE_OFFSET_MINUTES;
  }
}

export function useTimezone() {
  const [offsetMinutes, setOffsetMinutes] = useState(readInitialOffset);

  const selectOffset = useCallback((nextOffset: number) => {
    if (!VALID_OFFSETS.has(nextOffset)) return;
    setOffsetMinutes(nextOffset);
    try {
      window.localStorage.setItem(STORAGE_KEY, String(nextOffset));
    } catch {
      // Ignore storage errors (private browsing / disabled storage).
    }
  }, []);

  return { offsetMinutes, selectOffset };
}
