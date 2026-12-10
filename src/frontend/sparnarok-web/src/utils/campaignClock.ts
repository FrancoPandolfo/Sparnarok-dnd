export type CampaignWeather = 'clear' | 'cloudy' | 'rain' | 'storm' | 'fog' | 'snow';
export type TimeOfDaySegment = 'dawn' | 'morning' | 'afternoon' | 'evening' | 'night';

export interface CampaignClockState {
  day: number;
  hour: number;
  minute: number;
  weather: CampaignWeather;
}

export const WEATHER_OPTIONS: readonly CampaignWeather[] = [
  'clear',
  'cloudy',
  'rain',
  'storm',
  'fog',
  'snow',
];

export const WEATHER_ICONS: Record<CampaignWeather, string> = {
  clear: '☀️',
  cloudy: '⛅',
  rain: '🌧️',
  storm: '⛈️',
  fog: '🌫️',
  snow: '❄️',
};

/**
 * Avanza el reloj de campaña una cantidad de minutos (gestionando rollover de horas y días).
 */
export function advanceCampaignTime(
  state: CampaignClockState,
  deltaMinutes: number
): CampaignClockState {
  const safeDelta = Math.max(0, Math.floor(deltaMinutes) || 0);
  const totalMinutes = (state.day - 1) * 1440 + state.hour * 60 + state.minute + safeDelta;
  const nextDay = Math.floor(totalMinutes / 1440) + 1;
  const remainder = totalMinutes % 1440;
  const nextHour = Math.floor(remainder / 60);
  const nextMinute = remainder % 60;

  return {
    ...state,
    day: nextDay,
    hour: nextHour,
    minute: nextMinute,
  };
}

/**
 * Devuelve el segmento del día según la hora (0-23).
 */
export function getTimeOfDaySegment(hour: number): TimeOfDaySegment {
  if (hour >= 5 && hour < 8) return 'dawn';
  if (hour >= 8 && hour < 12) return 'morning';
  if (hour >= 12 && hour < 18) return 'afternoon';
  if (hour >= 18 && hour < 21) return 'evening';
  return 'night';
}

export function formatClockTime(hour: number, minute: number): string {
  return `${String(hour).padStart(2, '0')}:${String(minute).padStart(2, '0')}`;
}

export function rollRandomWeather(rngFn: () => number = Math.random): CampaignWeather {
  const idx = Math.min(WEATHER_OPTIONS.length - 1, Math.floor(Math.max(0, rngFn()) * WEATHER_OPTIONS.length));
  return WEATHER_OPTIONS[idx];
}

export function loadCampaignClockState(partyId: string): CampaignClockState {
  const key = `sparnarok_campaign_clock_${partyId || 'quick-session'}`;
  try {
    const raw = window.localStorage.getItem(key);
    if (raw) {
      const parsed = JSON.parse(raw) as CampaignClockState;
      if (
        parsed &&
        typeof parsed.day === 'number' &&
        typeof parsed.hour === 'number' &&
        typeof parsed.minute === 'number' &&
        WEATHER_OPTIONS.includes(parsed.weather)
      ) {
        return parsed;
      }
    }
  } catch {
    // Fallback por defecto
  }
  return { day: 1, hour: 8, minute: 0, weather: 'clear' };
}

export function saveCampaignClockState(partyId: string, state: CampaignClockState): void {
  const key = `sparnarok_campaign_clock_${partyId || 'quick-session'}`;
  try {
    window.localStorage.setItem(key, JSON.stringify(state));
  } catch {
    // Ignorar errores de cuota
  }
}
