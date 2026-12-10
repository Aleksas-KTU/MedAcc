import type {
  ActionDto,
  AdminUserSummaryDto,
  AuthResponse,
  CommentDto,
  ConditionDto,
  DrugDto,
  PagedResponse,
  PatientDashboardDto,
  PatientDto,
  ProblemDetails,
  RegisterPayload,
  StatusType,
  TreatmentDto,
  TwoFactorChallengeResponse,
  UserProfile,
  UserRole,
} from '@/types/api';

function resolveApiBaseUrl(): string {
  const configured = process.env.EXPO_PUBLIC_API_URL;
  if (configured !== undefined) {
    return configured.replace(/\/+$/, '');
  }
  if (typeof window !== 'undefined' && window.location) {
    const { hostname, port } = window.location;
    if ((hostname === 'localhost' || hostname === '127.0.0.1') && port === '8081') {
      return 'http://localhost:8080';
    }
    return '';
  }
  return '';
}

export const API_BASE_URL = resolveApiBaseUrl();

const ACCESS_TOKEN_KEY = 'medacc_access_token';
const REFRESH_TOKEN_KEY = 'medacc_refresh_token';

function isBrowser(): boolean {
  return typeof window !== 'undefined' && typeof window.localStorage !== 'undefined';
}

export function getStoredAccessToken(): string | null {
  if (!isBrowser()) return null;
  return window.localStorage.getItem(ACCESS_TOKEN_KEY);
}

export function getStoredRefreshToken(): string | null {
  if (!isBrowser()) return null;
  return window.localStorage.getItem(REFRESH_TOKEN_KEY);
}

let onSessionExpiredHandler: (() => void) | null = null;
let sessionExpiredNotified = false;

export function setOnSessionExpired(handler: (() => void) | null): void {
  onSessionExpiredHandler = handler;
}

function notifySessionExpired(): void {
  clearTokens();
  if (!sessionExpiredNotified) {
    sessionExpiredNotified = true;
    onSessionExpiredHandler?.();
  }
}

export function saveTokens(accessToken: string, refreshToken: string): void {
  sessionExpiredNotified = false;
  if (!isBrowser()) return;
  window.localStorage.setItem(ACCESS_TOKEN_KEY, accessToken);
  window.localStorage.setItem(REFRESH_TOKEN_KEY, refreshToken);
}

export function clearTokens(): void {
  if (!isBrowser()) return;
  window.localStorage.removeItem(ACCESS_TOKEN_KEY);
  window.localStorage.removeItem(REFRESH_TOKEN_KEY);
}

export class ApiError extends Error {
  status: number;
  detail: string;

  constructor(status: number, message: string, detail?: string) {
    super(detail || message);
    this.status = status;
    this.detail = detail || message;
  }
}

let refreshInFlight: Promise<boolean> | null = null;

async function tryRefreshSession(): Promise<boolean> {
  if (refreshInFlight) return refreshInFlight;

  refreshInFlight = (async () => {
    const refreshToken = getStoredRefreshToken();
    if (!refreshToken) return false;

    try {
      const res = await fetch(`${API_BASE_URL}/api/auth/refresh`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ refreshToken }),
      });
      if (!res.ok) {
        notifySessionExpired();
        return false;
      }
      const data = (await res.json()) as AuthResponse;
      saveTokens(data.accessToken, data.refreshToken);
      return true;
    } catch {
      return false;
    } finally {
      refreshInFlight = null;
    }
  })();

  return refreshInFlight;
}

async function parseError(res: Response): Promise<ApiError> {
  let message = `Request failed (${res.status})`;
  let detail = message;
  try {
    const body = (await res.json()) as ProblemDetails & { errors?: Record<string, string[]> };
    if (body.detail) detail = body.detail;
    else if (body.errors) {
      const firstErr = Object.values(body.errors).flat()[0];
      if (firstErr) detail = firstErr;
    } else if (body.title) {
      detail = body.title;
    }
    message = body.title || message;
  } catch {
    // Non-JSON response fallback
  }
  return new ApiError(res.status, message, detail);
}

async function request<T>(
  path: string,
  options: RequestInit = {},
  allowRefresh = true
): Promise<T> {
  const headers = new Headers(options.headers);
  const isFormData = typeof FormData !== 'undefined' && options.body instanceof FormData;
  if (!headers.has('Content-Type') && options.body && !isFormData) {
    headers.set('Content-Type', 'application/json');
  }

  const token = getStoredAccessToken();
  if (token) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  const res = await fetch(`${API_BASE_URL}${path}`, {
    ...options,
    headers,
  });

  if (
    res.status === 401 &&
    allowRefresh &&
    !path.startsWith('/api/auth/login') &&
    !path.startsWith('/api/auth/refresh') &&
    !path.startsWith('/api/auth/logout')
  ) {
    const refreshed = await tryRefreshSession();
    if (refreshed) {
      return request<T>(path, options, false);
    }
    notifySessionExpired();
  }

  if (!res.ok) {
    throw await parseError(res);
  }

  if (res.status === 204) {
    return undefined as T;
  }

  return (await res.json()) as T;
}

export function resolveAssetUrl(url?: string | null): string {
  const trimmed = url?.trim() ?? '';
  if (!trimmed) return '';
  if (trimmed.startsWith('/uploads/')) {
    return `${API_BASE_URL}${trimmed}`;
  }
  return trimmed;
}

export const api = {
  // ==================== AUTH ====================
  async login(userName: string, password: string): Promise<AuthResponse | TwoFactorChallengeResponse> {
    const data = await request<AuthResponse | TwoFactorChallengeResponse>(
      '/api/auth/login',
      {
        method: 'POST',
        body: JSON.stringify({ userName, password }),
      },
      false
    );
    if ('accessToken' in data) {
      saveTokens(data.accessToken, data.refreshToken);
    }
    return data;
  },

  async verify2fa(twoFactorToken: string, code: string): Promise<AuthResponse> {
    const data = await request<AuthResponse>(
      '/api/auth/2fa/verify',
      {
        method: 'POST',
        body: JSON.stringify({ twoFactorToken, code }),
      },
      false
    );
    saveTokens(data.accessToken, data.refreshToken);
    return data;
  },

  async register(payload: RegisterPayload): Promise<AuthResponse> {
    const data = await request<AuthResponse>(
      '/api/auth/register',
      {
        method: 'POST',
        body: JSON.stringify(payload),
      },
      false
    );
    saveTokens(data.accessToken, data.refreshToken);
    return data;
  },

  async logout(): Promise<void> {
    const refreshToken = getStoredRefreshToken();
    try {
      if (getStoredAccessToken()) {
        await request('/api/auth/logout', {
          method: 'POST',
          body: JSON.stringify({ refreshToken }),
        }, false);
      }
    } catch {
      // Ignore expired/network errors during logout so local sign-out always succeeds
    } finally {
      clearTokens();
    }
  },

  getMe(): Promise<UserProfile> {
    return request<UserProfile>('/api/auth/me');
  },

  // ==================== PATIENTS & DASHBOARD ====================
  listPatients(page = 1, pageSize = 20, search = ''): Promise<PagedResponse<PatientDto>> {
    const qs = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim()) qs.set('search', search.trim());
    return request<PagedResponse<PatientDto>>(`/api/patients?${qs.toString()}`);
  },

  getPatientDashboard(patientId: number): Promise<PatientDashboardDto> {
    return request<PatientDashboardDto>(`/api/patients/${patientId}/dashboard`);
  },

  assignDoctor(patientId: number, doctorUserId: number): Promise<unknown> {
    return request(`/api/patients/${patientId}/doctors/${doctorUserId}`, { method: 'POST' });
  },

  revokeDoctor(patientId: number, doctorUserId: number): Promise<void> {
    return request<void>(`/api/patients/${patientId}/doctors/${doctorUserId}`, { method: 'DELETE' });
  },

  // ==================== CONDITIONS ====================
  listConditions(params: {
    patientId?: number;
    status?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  } = {}): Promise<PagedResponse<ConditionDto>> {
    const qs = new URLSearchParams({
      page: String(params.page ?? 1),
      pageSize: String(params.pageSize ?? 12),
    });
    if (params.status && params.status !== 'All') qs.set('status', params.status);
    if (params.search?.trim()) qs.set('search', params.search.trim());
    const path = params.patientId
      ? `/api/patients/${params.patientId}/conditions?${qs.toString()}`
      : `/api/conditions?${qs.toString()}`;
    return request<PagedResponse<ConditionDto>>(path);
  },

  createCondition(payload: {
    patientId: number;
    name: string;
    note?: string;
    status: StatusType;
  }): Promise<ConditionDto> {
    return request<ConditionDto>(`/api/patients/${payload.patientId}/conditions`, {
      method: 'POST',
      body: JSON.stringify({
        name: payload.name,
        note: payload.note || null,
        status: payload.status,
      }),
    });
  },

  updateCondition(
    conditionId: number,
    payload: { name: string; note?: string; status: StatusType }
  ): Promise<ConditionDto> {
    return request<ConditionDto>(`/api/conditions/${conditionId}`, {
      method: 'PUT',
      body: JSON.stringify({
        name: payload.name,
        note: payload.note || null,
        status: payload.status,
      }),
    });
  },

  deleteCondition(conditionId: number): Promise<void> {
    return request<void>(`/api/conditions/${conditionId}`, { method: 'DELETE' });
  },

  // ==================== TREATMENTS ====================
  listTreatments(params: {
    conditionId?: number;
    status?: string;
    isProofRequired?: string;
    search?: string;
    page?: number;
    pageSize?: number;
  } = {}): Promise<PagedResponse<TreatmentDto>> {
    const qs = new URLSearchParams({
      page: String(params.page ?? 1),
      pageSize: String(params.pageSize ?? 12),
    });
    if (params.status && params.status !== 'All') qs.set('status', params.status);
    if (params.isProofRequired === 'true' || params.isProofRequired === 'false') {
      qs.set('isProofRequired', params.isProofRequired);
    }
    if (params.search?.trim()) qs.set('search', params.search.trim());
    const path = params.conditionId
      ? `/api/conditions/${params.conditionId}/treatments?${qs.toString()}`
      : `/api/treatments?${qs.toString()}`;
    return request<PagedResponse<TreatmentDto>>(path);
  },

  createTreatment(payload: {
    conditionId: number;
    name: string;
    note?: string;
    status: StatusType;
    startDate: string;
    endDate?: string;
    isProofRequired: boolean;
  }): Promise<TreatmentDto> {
    return request<TreatmentDto>(`/api/conditions/${payload.conditionId}/treatments`, {
      method: 'POST',
      body: JSON.stringify({
        name: payload.name,
        note: payload.note || null,
        status: payload.status,
        startDate: payload.startDate,
        endDate: payload.endDate || null,
        isProofRequired: payload.isProofRequired,
      }),
    });
  },

  updateTreatment(
    treatmentId: number,
    payload: {
      name: string;
      note?: string;
      status: StatusType;
      startDate: string;
      endDate?: string;
      isProofRequired: boolean;
    }
  ): Promise<TreatmentDto> {
    return request<TreatmentDto>(`/api/treatments/${treatmentId}`, {
      method: 'PUT',
      body: JSON.stringify({
        name: payload.name,
        note: payload.note || null,
        status: payload.status,
        startDate: payload.startDate,
        endDate: payload.endDate || null,
        isProofRequired: payload.isProofRequired,
      }),
    });
  },

  deleteTreatment(treatmentId: number): Promise<void> {
    return request<void>(`/api/treatments/${treatmentId}`, { method: 'DELETE' });
  },

  // ==================== ACTIONS (3-OBJECT HIERARCHY) & COMMENTS ====================
  listActions(params: {
    conditionId?: number;
    treatmentId?: number;
    completed?: string;
    page?: number;
    pageSize?: number;
  } = {}): Promise<PagedResponse<ActionDto>> {
    const qs = new URLSearchParams({
      page: String(params.page ?? 1),
      pageSize: String(params.pageSize ?? 12),
    });
    if (params.completed === 'true' || params.completed === 'false') {
      qs.set('completed', params.completed);
    }
    let path = `/api/actions?${qs.toString()}`;
    if (params.conditionId && params.treatmentId) {
      path = `/api/conditions/${params.conditionId}/treatments/${params.treatmentId}/actions?${qs.toString()}`;
    } else if (params.treatmentId) {
      path = `/api/treatments/${params.treatmentId}/actions?${qs.toString()}`;
    }
    return request<PagedResponse<ActionDto>>(path);
  },

  createAction(payload: {
    conditionId?: number;
    courseOfTreatmentId: number;
    drugId?: number | null;
    date: string;
    completed: boolean;
    instruction: string;
    fotoProof?: string;
  }): Promise<ActionDto> {
    const path = payload.conditionId
      ? `/api/conditions/${payload.conditionId}/treatments/${payload.courseOfTreatmentId}/actions`
      : `/api/treatments/${payload.courseOfTreatmentId}/actions`;
    return request<ActionDto>(path, {
      method: 'POST',
      body: JSON.stringify({
        drugId: payload.drugId || null,
        date: payload.date,
        completed: payload.completed,
        instruction: payload.instruction,
        fotoProof: payload.fotoProof || null,
      }),
    });
  },

  updateAction(
    actionId: number,
    payload: {
      drugId?: number | null;
      date: string;
      completed: boolean;
      instruction: string;
      fotoProof?: string | null;
    }
  ): Promise<ActionDto> {
    return request<ActionDto>(`/api/actions/${actionId}`, {
      method: 'PUT',
      body: JSON.stringify({
        drugId: payload.drugId ?? null,
        date: payload.date,
        completed: payload.completed,
        instruction: payload.instruction,
        fotoProof: payload.fotoProof?.trim() ? payload.fotoProof.trim() : null,
      }),
    });
  },

  deleteAction(actionId: number): Promise<void> {
    return request<void>(`/api/actions/${actionId}`, { method: 'DELETE' });
  },

  uploadProofPhoto(file: File): Promise<{ url: string; fileName: string; size: number }> {
    const formData = new FormData();
    formData.append('file', file);
    return request<{ url: string; fileName: string; size: number }>('/api/proofs/upload', {
      method: 'POST',
      body: formData,
    });
  },

  listComments(actionId: number): Promise<PagedResponse<CommentDto>> {
    return request<PagedResponse<CommentDto>>(`/api/actions/${actionId}/comments?page=1&pageSize=50`);
  },

  createComment(actionId: number, textComment: string): Promise<CommentDto> {
    return request<CommentDto>(`/api/actions/${actionId}/comments`, {
      method: 'POST',
      body: JSON.stringify({ textComment }),
    });
  },

  updateComment(commentId: number, textComment: string): Promise<CommentDto> {
    return request<CommentDto>(`/api/comments/${commentId}`, {
      method: 'PUT',
      body: JSON.stringify({ textComment }),
    });
  },

  deleteComment(commentId: number): Promise<void> {
    return request<void>(`/api/comments/${commentId}`, { method: 'DELETE' });
  },

  // ==================== DRUGS ====================
  listDrugs(page = 1, pageSize = 12, search = ''): Promise<PagedResponse<DrugDto>> {
    const qs = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim()) qs.set('search', search.trim());
    return request<PagedResponse<DrugDto>>(`/api/drugs?${qs.toString()}`);
  },

  createDrug(payload: { name: string; makeUp: string }): Promise<DrugDto> {
    return request<DrugDto>('/api/drugs', {
      method: 'POST',
      body: JSON.stringify(payload),
    });
  },

  updateDrug(drugId: number, payload: { name: string; makeUp: string }): Promise<DrugDto> {
    return request<DrugDto>(`/api/drugs/${drugId}`, {
      method: 'PUT',
      body: JSON.stringify(payload),
    });
  },

  deleteDrug(drugId: number): Promise<void> {
    return request<void>(`/api/drugs/${drugId}`, { method: 'DELETE' });
  },

  // ==================== ADMIN ====================
  listAdminUsers(page = 1, pageSize = 20, search = ''): Promise<PagedResponse<AdminUserSummaryDto>> {
    const qs = new URLSearchParams({ page: String(page), pageSize: String(pageSize) });
    if (search.trim()) qs.set('search', search.trim());
    return request<PagedResponse<AdminUserSummaryDto>>(`/api/admin/users?${qs.toString()}`);
  },

  assignUserRole(userId: number, role: UserRole): Promise<AdminUserSummaryDto> {
    return request<AdminUserSummaryDto>(`/api/admin/users/${userId}/role`, {
      method: 'PUT',
      body: JSON.stringify({ role }),
    });
  },
};
