import type { WorkerConfig } from './config.js';

export interface UpcomingReservation {
  reservationId: string;
  userEmail: string;
  userDisplayName: string;
  equipmentName: string;
  reference: string;
  inventoryName: string;
  startsAt: string;
  endsAt: string;
}

export async function fetchUpcomingReservations(config: WorkerConfig): Promise<UpcomingReservation[]> {
  const url = `${config.apiBaseUrl}/api/internal/reservations/upcoming?windowHours=${config.reminderWindowHours}`;
  const res = await fetch(url, {
    headers: { 'X-Internal-Api-Key': config.internalApiKey },
  });
  if (!res.ok) {
    throw new Error(`fetchUpcomingReservations failed: ${res.status} ${res.statusText}`);
  }
  return (await res.json()) as UpcomingReservation[];
}

export async function claimReminder(config: WorkerConfig, reservationId: string): Promise<boolean> {
  const url = `${config.apiBaseUrl}/api/internal/reservations/${reservationId}/claim-reminder`;
  const res = await fetch(url, {
    method: 'POST',
    headers: { 'X-Internal-Api-Key': config.internalApiKey },
  });
  if (res.status === 409) return false;
  if (!res.ok) {
    throw new Error(`claimReminder failed for ${reservationId}: ${res.status} ${res.statusText}`);
  }
  return true;
}
