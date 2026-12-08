import React, { useCallback, useEffect, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import { EditIcon, PlusIcon, TrashIcon } from '@/components/Icons';
import { Modal } from '@/components/Modal';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError } from '@/services/api';
import type { AdminUserSummaryDto, PatientDto, UserRole } from '@/types/api';

export default function AdminScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();

  const isAdmin = hasRole('Admin');

  const [users, setUsers] = useState<AdminUserSummaryDto[]>([]);
  const [patients, setPatients] = useState<PatientDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [saving, setSaving] = useState(false);

  // Role modal
  const [roleUser, setRoleUser] = useState<AdminUserSummaryDto | null>(null);
  const [selectedRole, setSelectedRole] = useState<UserRole>('Patient');

  // Assign doctor modal
  const [assignPatient, setAssignPatient] = useState<PatientDto | null>(null);
  const [selectedDoctorUserId, setSelectedDoctorUserId] = useState<number>(0);

  // Revoke doctor modal
  const [revoking, setRevoking] = useState<{ patientId: number; patientName: string; doctorId: number; doctorName: string } | null>(null);

  const loadData = useCallback(async () => {
    if (!user || !isAdmin) {
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const [usersRes, patientsRes] = await Promise.all([
        api.listAdminUsers(1, 50),
        api.listPatients(1, 50),
      ]);
      setUsers(usersRes.items);
      setPatients(patientsRes.items);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load admin data.', 'error');
    } finally {
      setLoading(false);
    }
  }, [user, isAdmin, showToast]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const doctors = users.filter((u) => u.roles.includes('Doctor'));

  const openRoleModal = (u: AdminUserSummaryDto) => {
    setRoleUser(u);
    setSelectedRole(u.roles[0] ?? 'Patient');
  };

  const handleSaveRole = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!roleUser) return;
    setSaving(true);
    try {
      await api.assignUserRole(roleUser.id, selectedRole);
      showToast(`Updated ${roleUser.name} to ${selectedRole}.`, 'success');
      setRoleUser(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to assign role.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const openAssignDoctor = (p: PatientDto) => {
    setAssignPatient(p);
    setSelectedDoctorUserId(doctors[0]?.id ?? 0);
  };

  const handleAssignDoctor = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!assignPatient || !selectedDoctorUserId) return;
    setSaving(true);
    try {
      await api.assignDoctor(assignPatient.id, selectedDoctorUserId);
      showToast('Doctor assigned to patient.', 'success');
      setAssignPatient(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to assign doctor.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleRevokeDoctor = async () => {
    if (!revoking) return;
    setSaving(true);
    try {
      await api.revokeDoctor(revoking.patientId, revoking.doctorId);
      showToast('Doctor unassigned from patient.', 'success');
      setRevoking(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to revoke doctor assignment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppShell>
      <div className="page-header">
        <div>
          <h1 className="page-title">Admin Governance</h1>
          <p className="page-subtitle">
            Assign Doctor roles and manage Patient–Doctor relationships (clinical PHI stays hidden)
          </p>
        </div>
      </div>

      {!isAdmin ? (
        <div className="notice-box">
          <strong>Forbidden:</strong> Only administrators can access user role and relationship governance.
        </div>
      ) : loading ? (
        <div className="spinner-wrap">
          <div className="spinner" />
          <span>Loading governance records...</span>
        </div>
      ) : (
        <>
          <h2 style={{ fontSize: '1.15rem', marginBottom: '0.75rem' }}>User Accounts &amp; Roles</h2>
          <div className="grid-cards" style={{ marginBottom: '2rem' }}>
            {users.map((u) => (
              <article key={u.id} className="card">
                <div className="card-title-row">
                  <h3 className="card-title">{u.name}</h3>
                  <span className="badge badge-active">{u.roles.join(', ')}</span>
                </div>
                <p className="card-meta">
                  <strong>Username:</strong> {u.userName} (ID #{u.id})
                </p>
                {u.id !== user?.id && (
                  <div className="card-actions">
                    <button type="button" className="btn btn-secondary btn-sm" onClick={() => openRoleModal(u)}>
                      <EditIcon />
                      <span>Change Role</span>
                    </button>
                  </div>
                )}
              </article>
            ))}
          </div>

          <h2 style={{ fontSize: '1.15rem', marginBottom: '0.75rem' }}>
            Patient–Doctor Assignments (PHI Redacted)
          </h2>
          <div className="grid-cards">
            {patients.map((p) => (
              <article key={p.id} className="card">
                <div className="card-title-row">
                  <h3 className="card-title">{p.name}</h3>
                  <span className="badge badge-muted">Patient #{p.id}</span>
                </div>
                <p className="card-meta">
                  <strong>Username:</strong> {p.userName}
                </p>
                <div style={{ marginTop: '0.5rem' }}>
                  <strong style={{ fontSize: '0.85rem' }}>Assigned Doctors:</strong>
                  {p.doctors.length === 0 ? (
                    <p className="card-meta">None assigned</p>
                  ) : (
                    <div style={{ display: 'flex', flexDirection: 'column', gap: '0.4rem', marginTop: '0.35rem' }}>
                      {p.doctors.map((d) => (
                        <div
                          key={d.userId}
                          style={{
                            display: 'flex',
                            alignItems: 'center',
                            justifyContent: 'space-between',
                            padding: '0.35rem 0.55rem',
                            borderRadius: '6px',
                            backgroundColor: '#f1f5f9',
                            fontSize: '0.85rem',
                          }}
                        >
                          <span>{d.name}</span>
                          <button
                            type="button"
                            className="btn btn-danger btn-sm"
                            onClick={() =>
                              setRevoking({
                                patientId: p.id,
                                patientName: p.name,
                                doctorId: d.userId,
                                doctorName: d.name,
                              })
                            }
                          >
                            <TrashIcon />
                            <span>Revoke</span>
                          </button>
                        </div>
                      ))}
                    </div>
                  )}
                </div>

                <div className="card-actions">
                  <button type="button" className="btn btn-primary btn-sm" onClick={() => openAssignDoctor(p)}>
                    <PlusIcon />
                    <span>Assign Doctor</span>
                  </button>
                </div>
              </article>
            ))}
          </div>
        </>
      )}

      <Modal open={Boolean(roleUser)} title={`Change Role — ${roleUser?.name}`} onClose={() => setRoleUser(null)}>
        <form onSubmit={(e) => void handleSaveRole(e)} className="form-grid">
          <div className="field">
            <label htmlFor="admin-role-select">Role</label>
            <select
              id="admin-role-select"
              className="select"
              value={selectedRole}
              onChange={(e) => setSelectedRole(e.target.value as UserRole)}
            >
              <option value="Patient">Patient</option>
              <option value="Buddy">Buddy</option>
              <option value="Doctor">Doctor</option>
              <option value="Admin">Admin</option>
            </select>
          </div>
          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setRoleUser(null)}>
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={saving}>
              {saving ? 'Updating...' : 'Update Role'}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={Boolean(assignPatient)}
        title={`Assign Doctor — ${assignPatient?.name}`}
        onClose={() => setAssignPatient(null)}
      >
        <form onSubmit={(e) => void handleAssignDoctor(e)} className="form-grid">
          <div className="field">
            <label htmlFor="admin-doc-select">Doctor</label>
            <select
              id="admin-doc-select"
              className="select"
              value={selectedDoctorUserId}
              onChange={(e) => setSelectedDoctorUserId(Number(e.target.value))}
              required
            >
              {doctors.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name} ({d.userName})
                </option>
              ))}
            </select>
          </div>
          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setAssignPatient(null)}>
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={saving || doctors.length === 0}>
              {saving ? 'Assigning...' : 'Assign Doctor'}
            </button>
          </div>
        </form>
      </Modal>

      <Modal open={Boolean(revoking)} title="Revoke Doctor Assignment" onClose={() => setRevoking(null)}>
        <p style={{ marginTop: 0 }}>
          Remove <strong>{revoking?.doctorName}</strong> from patient <strong>{revoking?.patientName}</strong>?
        </p>
        <div className="dialog-footer">
          <button type="button" className="btn btn-secondary" onClick={() => setRevoking(null)}>
            Cancel
          </button>
          <button type="button" className="btn btn-danger" disabled={saving} onClick={() => void handleRevokeDoctor()}>
            {saving ? 'Revoking...' : 'Revoke'}
          </button>
        </div>
      </Modal>
    </AppShell>
  );
}
