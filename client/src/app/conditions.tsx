import { useRouter } from 'expo-router';
import React, { useCallback, useEffect, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import { EditIcon, PlusIcon, TrashIcon, TreatmentIcon } from '@/components/Icons';
import { Modal } from '@/components/Modal';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError } from '@/services/api';
import type { ConditionDto, PatientDto, StatusType } from '@/types/api';

export default function ConditionsScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();
  const router = useRouter();

  const isDoctor = hasRole('Doctor');
  const isPatient = hasRole('Patient');
  const canViewClinical = isDoctor || isPatient;

  const [items, setItems] = useState<ConditionDto[]>([]);
  const [patients, setPatients] = useState<PatientDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [filterPatientId, setFilterPatientId] = useState('All');
  const [statusFilter, setStatusFilter] = useState('All');
  const [search, setSearch] = useState('');

  // Modal state
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ConditionDto | null>(null);
  const [deleting, setDeleting] = useState<ConditionDto | null>(null);
  const [saving, setSaving] = useState(false);

  const [patientId, setPatientId] = useState<number>(1);
  const [name, setName] = useState('');
  const [note, setNote] = useState('');
  const [status, setStatus] = useState<StatusType>('Active');

  const loadData = useCallback(async () => {
    if (!user || !canViewClinical) {
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const [condRes, patRes] = await Promise.all([
        api.listConditions({
          patientId: isDoctor && filterPatientId !== 'All' ? Number(filterPatientId) : undefined,
          status: statusFilter,
          search,
          page,
          pageSize: 9,
        }),
        isDoctor ? api.listPatients(1, 50) : Promise.resolve(null),
      ]);
      setItems(condRes.items);
      setTotalPages(condRes.totalPages);
      if (patRes) {
        setPatients(patRes.items);
      }
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load conditions.', 'error');
    } finally {
      setLoading(false);
    }
  }, [user, canViewClinical, isDoctor, filterPatientId, statusFilter, search, page, showToast]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const openCreate = () => {
    setEditing(null);
    setPatientId(filterPatientId !== 'All' ? Number(filterPatientId) : (patients[0]?.id ?? 0));
    setName('');
    setNote('');
    setStatus('Active');
    setFormOpen(true);
  };

  const openEdit = (item: ConditionDto) => {
    setEditing(item);
    setPatientId(item.patientId);
    setName(item.name);
    setNote(item.note ?? '');
    setStatus(item.status);
    setFormOpen(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      if (editing) {
        await api.updateCondition(editing.id, { name: name.trim(), note: note.trim(), status });
        showToast('Condition updated.', 'success');
      } else {
        await api.createCondition({ patientId, name: name.trim(), note: note.trim(), status });
        showToast('Condition created.', 'success');
      }
      setFormOpen(false);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to save condition.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async () => {
    if (!deleting) return;
    setSaving(true);
    try {
      await api.deleteCondition(deleting.id);
      showToast('Condition deleted.', 'success');
      setDeleting(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to delete condition.', 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppShell>
      <div className="page-header">
        <div>
          <h1 className="page-title">Medical Conditions</h1>
          <p className="page-subtitle">Level 1 of the clinical hierarchy: Condition → Treatment → Action</p>
        </div>
        {isDoctor && (
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            <PlusIcon />
            <span>New Condition</span>
          </button>
        )}
      </div>

      {!canViewClinical ? (
        <div className="notice-box">
          <strong>Access Restricted:</strong> Medical conditions contain clinical PHI and are visible only to the
          patient and their assigned doctor.
        </div>
      ) : (
        <>
          <form
            className="toolbar"
            onSubmit={(e) => {
              e.preventDefault();
              setPage(1);
              void loadData();
            }}
          >
            <div className="field" style={{ flex: 1, minWidth: '200px' }}>
              <label htmlFor="cond-search">Search</label>
              <input
                id="cond-search"
                type="search"
                className="input"
                placeholder="Search condition name or notes..."
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setPage(1);
                }}
              />
            </div>

            {isDoctor && (
              <div className="field" style={{ minWidth: '200px' }}>
                <label htmlFor="cond-patient-filter">Patient</label>
                <select
                  id="cond-patient-filter"
                  className="select"
                  value={filterPatientId}
                  onChange={(e) => {
                    setFilterPatientId(e.target.value);
                    setPage(1);
                  }}
                >
                  <option value="All">All Patients</option>
                  {patients.map((p) => (
                    <option key={p.id} value={String(p.id)}>
                      {p.name} ({p.userName})
                    </option>
                  ))}
                </select>
              </div>
            )}

            <div className="field" style={{ minWidth: '160px' }}>
              <label htmlFor="cond-status-filter">Status</label>
              <select
                id="cond-status-filter"
                className="select"
                value={statusFilter}
                onChange={(e) => {
                  setStatusFilter(e.target.value);
                  setPage(1);
                }}
              >
                <option value="All">All</option>
                <option value="Active">Active</option>
                <option value="Resolved">Resolved</option>
              </select>
            </div>
          </form>

          {loading ? (
            <div className="spinner-wrap">
              <div className="spinner" />
              <span>Loading conditions...</span>
            </div>
          ) : items.length === 0 ? (
            <div className="empty-state">No conditions match your current filter.</div>
          ) : (
            <div className="grid-cards">
              {items.map((item) => (
                <article key={item.id} className="card">
                  <div className="card-title-row">
                    <h2 className="card-title">{item.name}</h2>
                    <span className={`badge ${item.status === 'Active' ? 'badge-active' : 'badge-resolved'}`}>
                      {item.status}
                    </span>
                  </div>
                  <p className="card-meta">
                    <strong>Patient:</strong> {item.patientName || `#${item.patientId}`}
                  </p>
                  <p className="card-meta">{item.note || 'No clinical notes recorded.'}</p>
                  <p className="card-meta">
                    <strong>Treatments:</strong> {item.treatmentsCount}
                  </p>
                  <div className="card-actions">
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      onClick={() =>
                        router.push({
                          pathname: '/treatments',
                          params: { conditionId: String(item.id) },
                        })
                      }
                    >
                      <TreatmentIcon size={16} />
                      <span>Treatments ({item.treatmentsCount})</span>
                    </button>
                    {isDoctor && (
                      <>
                        <button
                          type="button"
                          className="btn btn-primary btn-sm"
                          onClick={() =>
                            router.push({
                              pathname: '/treatments',
                              params: { conditionId: String(item.id), create: '1' },
                            })
                          }
                        >
                          <PlusIcon />
                          <span>Treatment</span>
                        </button>
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => openEdit(item)}>
                          <EditIcon />
                          <span>Edit</span>
                        </button>
                        <button type="button" className="btn btn-danger btn-sm" onClick={() => setDeleting(item)}>
                          <TrashIcon />
                          <span>Delete</span>
                        </button>
                      </>
                    )}
                  </div>
                </article>
              ))}
            </div>
          )}

          <div className="pagination-bar">
            <span className="card-meta">
              Page {page} of {totalPages}
            </span>
            <div style={{ display: 'flex', gap: '0.5rem' }}>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                disabled={page <= 1}
                onClick={() => setPage((p) => Math.max(1, p - 1))}
              >
                Previous
              </button>
              <button
                type="button"
                className="btn btn-secondary btn-sm"
                disabled={page >= totalPages}
                onClick={() => setPage((p) => p + 1)}
              >
                Next
              </button>
            </div>
          </div>
        </>
      )}

      <Modal
        open={formOpen}
        title={editing ? 'Edit Condition' : 'Create Condition'}
        onClose={() => setFormOpen(false)}
      >
        <form onSubmit={(e) => void handleSave(e)} className="form-grid">
          {!editing && (
            <div className="field">
              <label htmlFor="cond-patient">Patient</label>
              {patients.length === 0 ? (
                <div className="notice-box" style={{ margin: 0 }}>
                  No patients are assigned to your doctor account yet. Ask an Admin to assign a patient first.
                </div>
              ) : (
                <select
                  id="cond-patient"
                  className="select"
                  value={patientId}
                  onChange={(e) => setPatientId(Number(e.target.value))}
                  required
                >
                  {patients.map((p) => (
                    <option key={p.id} value={p.id}>
                      {p.name} ({p.userName})
                    </option>
                  ))}
                </select>
              )}
            </div>
          )}

          <div className="field">
            <label htmlFor="cond-name">Condition Name</label>
            <input
              id="cond-name"
              type="text"
              className="input"
              minLength={2}
              value={name}
              onChange={(e) => setName(e.target.value)}
              required
            />
          </div>

          <fieldset className="fieldset-clean">
            <legend className="field-legend">Status</legend>
            <div className="radio-row">
              <label className="field-inline" htmlFor="cond-status-active">
                <input
                  id="cond-status-active"
                  type="radio"
                  name="cond-status"
                  value="Active"
                  checked={status === 'Active'}
                  onChange={() => setStatus('Active')}
                />
                <span>Active</span>
              </label>
              <label className="field-inline" htmlFor="cond-status-resolved">
                <input
                  id="cond-status-resolved"
                  type="radio"
                  name="cond-status"
                  value="Resolved"
                  checked={status === 'Resolved'}
                  onChange={() => setStatus('Resolved')}
                />
                <span>Resolved</span>
              </label>
            </div>
          </fieldset>

          <div className="field">
            <label htmlFor="cond-note">Clinical Notes</label>
            <textarea
              id="cond-note"
              className="textarea"
              value={note}
              onChange={(e) => setNote(e.target.value)}
            />
          </div>

          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setFormOpen(false)}>
              Cancel
            </button>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={saving || (!editing && patients.length === 0)}
            >
              {saving ? 'Saving...' : 'Save Condition'}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={Boolean(deleting)}
        title="Delete Condition"
        onClose={() => setDeleting(null)}
      >
        <p style={{ marginTop: 0 }}>
          Are you sure you want to delete <strong>{deleting?.name}</strong>? All linked treatments and actions will
          also be removed.
        </p>
        <div className="dialog-footer">
          <button type="button" className="btn btn-secondary" onClick={() => setDeleting(null)}>
            Cancel
          </button>
          <button type="button" className="btn btn-danger" disabled={saving} onClick={() => void handleDelete()}>
            {saving ? 'Deleting...' : 'Delete'}
          </button>
        </div>
      </Modal>
    </AppShell>
  );
}
