import { Link } from 'expo-router';
import React, { useEffect, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError } from '@/services/api';
import type { PatientDashboardDto, PatientDto } from '@/types/api';
import { formatIsoDateTime } from '@/utils/date';

export default function DashboardScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();

  const [loading, setLoading] = useState(true);
  const [patients, setPatients] = useState<PatientDto[]>([]);
  const [selectedPatientId, setSelectedPatientId] = useState<number | null>(null);
  const [dashboard, setDashboard] = useState<PatientDashboardDto | null>(null);

  const isDoctor = hasRole('Doctor');
  const isAdmin = hasRole('Admin');
  const isPatient = hasRole('Patient');
  const isBuddy = hasRole('Buddy');

  useEffect(() => {
    if (!user) return;
    let active = true;

    async function loadInitial() {
      setLoading(true);
      try {
        if (isAdmin && !isDoctor && !isPatient && !isBuddy) {
          const patPage = await api.listPatients(1, 10);
          if (active) setPatients(patPage.items);
          return;
        }

        const patPage = await api.listPatients(1, 20);
        if (!active) return;
        setPatients(patPage.items);

        const targetId = user?.patientId ?? patPage.items[0]?.id ?? null;
        setSelectedPatientId(targetId);

        if (targetId && !isAdmin) {
          const dash = await api.getPatientDashboard(targetId);
          if (active) setDashboard(dash);
        }
      } catch (err) {
        if (active) {
          showToast(err instanceof ApiError ? err.detail : 'Failed to load dashboard.', 'error');
        }
      } finally {
        if (active) setLoading(false);
      }
    }

    void loadInitial();
    return () => {
      active = false;
    };
  }, [user, isAdmin, isDoctor, isPatient, isBuddy, showToast]);

  const handleSelectPatient = async (patientId: number) => {
    setSelectedPatientId(patientId);
    if (isAdmin && !isDoctor) return;
    setLoading(true);
    try {
      const dash = await api.getPatientDashboard(patientId);
      setDashboard(dash);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load patient dashboard.', 'error');
    } finally {
      setLoading(false);
    }
  };

  return (
    <AppShell>
      <div className="hero-banner">
        <div>
          <h1 className="page-title">Welcome, {user?.name}</h1>
          <p className="page-subtitle" style={{ marginTop: '0.35rem' }}>
            {isDoctor && 'Manage assigned patients, clinical conditions, treatment courses, and scheduled doses.'}
            {!isDoctor && isPatient && 'Review your adherence progress, active treatments, and upcoming medication doses.'}
            {!isDoctor && !isPatient && isBuddy && 'Monitor medication adherence and receive missed-dose updates for your assigned patients.'}
            {isAdmin && !isDoctor && 'Manage user roles, doctor credentials, and patient–doctor assignments.'}
          </p>
          <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.5rem', marginTop: '1rem' }}>
            <Link href="/actions" className="btn btn-primary btn-sm">
              View Actions
            </Link>
            <Link href="/drugs" className="btn btn-secondary btn-sm">
              Drug Catalog
            </Link>
            {isAdmin && (
              <Link href="/admin" className="btn btn-secondary btn-sm">
                Open Admin Panel
              </Link>
            )}
          </div>
        </div>
        <img
          src="/medical-hero.svg"
          alt="Medication adherence overview graphic"
          className="responsive-img"
        />
      </div>

      {loading ? (
        <div className="spinner-wrap">
          <div className="spinner" />
          <span>Loading dashboard data...</span>
        </div>
      ) : (
        <>
          {patients.length > 1 && !isAdmin && (
            <div className="toolbar">
              <div className="field" style={{ minWidth: '260px' }}>
                <label htmlFor="dashboard-patient-select">Selected Patient</label>
                <select
                  id="dashboard-patient-select"
                  className="select"
                  value={selectedPatientId ?? ''}
                  onChange={(e) => void handleSelectPatient(Number(e.target.value))}
                >
                  {patients.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name} ({p.userName})
                    </option>
                  ))}
                </select>
              </div>
            </div>
          )}

          {dashboard && (
            <>
              <div className="stats-grid">
                <div className="stat-card">
                  <div className="stat-label">Adherence Rate</div>
                  <div className="stat-value">{dashboard.adherenceMetrics.adherenceRatePercent}%</div>
                </div>
                <div className="stat-card">
                  <div className="stat-label">Completed Doses</div>
                  <div className="stat-value">
                    {dashboard.adherenceMetrics.completedActions} / {dashboard.adherenceMetrics.totalScheduledActions}
                  </div>
                </div>
                <div className="stat-card">
                  <div className="stat-label">Upcoming Doses</div>
                  <div className="stat-value">{dashboard.adherenceMetrics.upcomingActions}</div>
                </div>
                <div className="stat-card">
                  <div className="stat-label">Proofs Uploaded</div>
                  <div className="stat-value">{dashboard.adherenceMetrics.proofsUploadedCount}</div>
                </div>
              </div>

              <div className="page-header" style={{ marginTop: '0.5rem' }}>
                <div>
                  <h2 style={{ margin: 0, fontSize: '1.2rem' }}>
                    Recent &amp; Upcoming Actions — {dashboard.patient.name}
                  </h2>
                  <p className="page-subtitle">
                    {isBuddy && !isDoctor && !isPatient
                      ? 'Clinical diagnoses and biometric notes are hidden to protect patient privacy.'
                      : `${dashboard.activeConditionsCount} active condition(s), ${dashboard.activeTreatmentsCount} active treatment(s)`}
                  </p>
                </div>
                <Link href="/actions" className="btn btn-secondary btn-sm">
                  Manage Actions
                </Link>
              </div>

              {dashboard.recentAndUpcomingActions.length === 0 ? (
                <div className="empty-state">No medication actions scheduled yet.</div>
              ) : (
                <div className="grid-cards">
                  {dashboard.recentAndUpcomingActions.slice(0, 6).map((act) => (
                    <article key={act.id} className="card">
                      <div className="card-title-row">
                        <h3 className="card-title">{act.drugName || 'Scheduled Dose'}</h3>
                        <span className={`badge ${act.completed ? 'badge-resolved' : 'badge-warn'}`}>
                          {act.completed ? 'Completed' : 'Pending'}
                        </span>
                      </div>
                      <p className="card-meta">
                        <strong>Time:</strong> {formatIsoDateTime(act.date)}
                      </p>
                      <p className="card-meta">{act.instruction || 'Follow clinical instructions.'}</p>
                      {act.fotoProof && (
                        <p className="card-meta" style={{ color: '#0F766E', fontWeight: 600 }}>
                          Photo proof attached
                        </p>
                      )}
                    </article>
                  ))}
                </div>
              )}
            </>
          )}

          {isAdmin && !isDoctor && (
            <div className="notice-box">
              <strong>Separation of Duties Active:</strong> As an Administrator, you can manage user roles and
              patient–doctor assignments in the <Link href="/admin">Admin tab</Link>, while clinical diagnoses and
              medication details remain private to the patient and their assigned doctor.
            </div>
          )}
        </>
      )}
    </AppShell>
  );
}
