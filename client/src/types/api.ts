export type StatusType = 'Active' | 'Resolved';

export type UserRole = 'Doctor' | 'Patient' | 'Buddy' | 'Admin';

export interface LinkDto {
  href: string;
  rel: string;
  method: string;
}

export interface PagedResponse<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
  links: LinkDto[];
}

export interface UserProfile {
  id: number;
  userName: string;
  name: string;
  roles: UserRole[];
  patientId?: number | null;
  links: LinkDto[];
}

export interface AuthResponse {
  accessToken: string;
  accessTokenExpiresAtUtc: string;
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
  tokenType: string;
  user: UserProfile;
  links: LinkDto[];
}

export interface TwoFactorChallengeResponse {
  requiresTwoFactor: boolean;
  twoFactorToken: string;
  expiresAtUtc: string;
  message: string;
  links: LinkDto[];
}

export interface RegisterPayload {
  userName: string;
  password: string;
  name: string;
  role: 'Patient' | 'Buddy';
  age?: number;
  weight?: number;
  sex?: string;
  height?: number;
  notes?: string;
}

export interface SimpleUserSummary {
  userId: number;
  userName: string;
  name: string;
}

export interface PatientDto {
  id: number;
  userId: number;
  userName: string;
  name: string;
  notes?: string | null;
  age?: number | null;
  weight?: number | null;
  sex?: string | null;
  height?: number | null;
  doctors: SimpleUserSummary[];
  buddies: SimpleUserSummary[];
  links: LinkDto[];
}

export interface ConditionDto {
  id: number;
  patientId: number;
  patientName?: string | null;
  name: string;
  note?: string | null;
  status: StatusType;
  treatmentsCount: number;
  links: LinkDto[];
}

export interface TreatmentDto {
  id: number;
  conditionId: number;
  conditionName?: string | null;
  patientId: number;
  name: string;
  note?: string | null;
  status: StatusType;
  startDate: string;
  endDate?: string | null;
  isProofRequired: boolean;
  actionsCount: number;
  links: LinkDto[];
}

export interface DrugDto {
  id: number;
  name: string;
  makeUp?: string | null;
  links: LinkDto[];
}

export interface ActionDto {
  id: number;
  courseOfTreatmentId: number;
  courseOfTreatmentName?: string | null;
  conditionId: number;
  patientId: number;
  drugId?: number | null;
  drugName?: string | null;
  date: string;
  completed: boolean;
  instruction?: string | null;
  isProofRequired: boolean;
  fotoProof?: string | null;
  commentsCount: number;
  links: LinkDto[];
}

export interface CommentDto {
  id: number;
  actionId: number;
  authorUserId?: number | null;
  authorName?: string | null;
  textComment: string;
  date: string;
  links: LinkDto[];
}

export interface ReminderDto {
  id: number;
  actionId: number;
  recipientUserId: number;
  recipientName?: string | null;
  targetTime: string;
  type: string;
  isSent: boolean;
  isCancelled: boolean;
  sentAt?: string | null;
  links: LinkDto[];
}

export interface AdherenceMetricsDto {
  totalScheduledActions: number;
  completedActions: number;
  overdueMissedActions: number;
  upcomingActions: number;
  adherenceRatePercent: number;
  proofsUploadedCount: number;
  activeRemindersCount: number;
}

export interface PatientDashboardDto {
  patient: PatientDto;
  activeConditionsCount: number;
  resolvedConditionsCount: number;
  activeTreatmentsCount: number;
  adherenceMetrics: AdherenceMetricsDto;
  activeConditions: ConditionDto[];
  activeTreatments: TreatmentDto[];
  recentAndUpcomingActions: ActionDto[];
  pendingReminders: ReminderDto[];
  links: LinkDto[];
}

export interface AdminUserSummaryDto {
  id: number;
  userName: string;
  name: string;
  roles: UserRole[];
  patientId?: number | null;
  links: LinkDto[];
}

export interface ProblemDetails {
  title?: string;
  status?: number;
  detail?: string;
}
