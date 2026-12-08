import { useLocalSearchParams, useRouter } from 'expo-router';
import React, { useCallback, useEffect, useRef, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import { ActionIcon, EditIcon, PlusIcon, TrashIcon } from '@/components/Icons';
import { Modal } from '@/components/Modal';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError } from '@/services/api';
import type { ConditionDto, PatientDto, StatusType, TreatmentDto } from '@/types/api';
import { isValidIsoDate, toDateInputValue } from '@/utils/date';

export default function TreatmentsScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();
  const router = useRouter();
  const params = useLocalSearchParams<{ conditionId?: string; create?: string }>();

  const isDoctor = hasRole('Doctor');
  const isPatient = hasRole('Patient');
  const canViewClinical = isDoctor || isPatient;

  const [items, setItems] = useState<TreatmentDto[]>([]);
  const [conditions, setConditions] = useState<ConditionDto[]>([]);
  const [patients, setPatients] = useState<PatientDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);

  const [filterPatientId, setFilterPatientId] = useState<string>('All');
  const [filterConditionId, setFilterConditionId] = useState<string>(
    params.conditionId ? String(params.conditionId) : 'All'
  );
  const [proofFilter, setProofFilter] = useState<string>('All');
  const [search, setSearch] = useState('');

  // Modal state
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<TreatmentDto | null>(null);
  const [deleting, setDeleting] = useState<TreatmentDto | null>(null);
  const [saving, setSaving] = useState(false);

  const [modalPatientId, setModalPatientId] = useState<string>('All');
  const [conditionId, setConditionId] = useState<number>(1);
  const [name, setName] = useState('');
  const [note, setNote] = useState('');
  const [status, setStatus] = useState<StatusType>('Active');
  const [startDate, setStartDate] = useState('2026-12-07');
  const [endDate, setEndDate] = useState('');
  const [isProofRequired, setIsProofRequired] = useState(false);
  const autoOpenedRef = useRef(false);

  const loadData = useCallback(async () => {
    if (!user || !canViewClinical) {
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const activePatientFilter = isDoctor && filterPatientId !== 'All' && filterConditionId === 'All';
      const [trtRes, condRes, patRes] = await Promise.all([
        api.listTreatments({
          conditionId: filterConditionId === 'All' ? undefined : Number(filterConditionId),
          isProofRequired: proofFilter,
          search,
          page: activePatientFilter ? 1 : page,
          pageSize: activePatientFilter ? 50 : 9,
        }),
        api.listConditions({ page: 1, pageSize: 50 }),
        isDoctor ? api.listPatients(1, 50) : Promise.resolve(null),
      ]);
      const filteredTreatments = activePatientFilter
        ? trtRes.items.filter((t) => t.patientId === Number(filterPatientId))
        : trtRes.items;
      setItems(filteredTreatments);
      setTotalPages(activePatientFilter ? 1 : trtRes.totalPages);
      setConditions(condRes.items);
      if (patRes) setPatients(patRes.items);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load treatments.', 'error');
    } finally {
      setLoading(false);
    }
  }, [user, canViewClinical, isDoctor, filterPatientId, filterConditionId, proofFilter, search, page, showToast]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const patientNameById = new Map<number, string>();
  patients.forEach((p) => patientNameById.set(p.id, p.name));
  conditions.forEach((c) => {
    if (c.patientName && !patientNameById.has(c.patientId)) {
      patientNameById.set(c.patientId, c.patientName);
    }
  });

  const getConditionLabel = (c: ConditionDto) => {
    const pName = c.patientName || patientNameById.get(c.patientId);
    return pName ? `${pName} — ${c.name}` : c.name;
  };

  const toolbarConditions =
    filterPatientId === 'All'
      ? conditions
      : conditions.filter((c) => c.patientId === Number(filterPatientId));

  const modalConditions =
    modalPatientId === 'All'
      ? conditions
      : conditions.filter((c) => c.patientId === Number(modalPatientId));

  const openCreate = useCallback(() => {
    setEditing(null);
    const selectedCond =
      filterConditionId !== 'All'
        ? conditions.find((c) => c.id === Number(filterConditionId))
        : undefined;
    const targetPatient = selectedCond ? String(selectedCond.patientId) : filterPatientId;
    const matching =
      targetPatient === 'All'
        ? conditions
        : conditions.filter((c) => c.patientId === Number(targetPatient));
    setModalPatientId(targetPatient);
    setConditionId(selectedCond?.id ?? matching[0]?.id ?? 0);
    setName('');
    setNote('');
    setStatus('Active');
    setStartDate(new Date().toISOString().slice(0, 10));
    setEndDate('');
    setIsProofRequired(false);
    setFormOpen(true);
  }, [conditions, filterConditionId, filterPatientId]);

  useEffect(() => {
    if (autoOpenedRef.current || loading || !isDoctor) return;
    if (params.create === '1' && params.conditionId) {
      autoOpenedRef.current = true;
      const timer = setTimeout(() => {
        openCreate();
      }, 0);
      return () => clearTimeout(timer);
    }
  }, [loading, isDoctor, params.create, params.conditionId, openCreate]);

  const openEdit = (item: TreatmentDto) => {
    setEditing(item);
    setConditionId(item.conditionId);
    setName(item.name);
    setNote(item.note ?? '');
    setStatus(item.status);
    setStartDate(toDateInputValue(item.startDate));
    setEndDate(toDateInputValue(item.endDate));
    setIsProofRequired(item.isProofRequired);
    setFormOpen(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    const trimmedStart = startDate.trim();
    const trimmedEnd = endDate.trim();
    if (!isValidIsoDate(trimmedStart)) {
      showToast('Enter a valid ISO 8601 start date (YYYY-MM-DD).', 'error');
      return;
    }
    if (trimmedEnd && !isValidIsoDate(trimmedEnd)) {
      showToast('Enter a valid ISO 8601 end date (YYYY-MM-DD).', 'error');
      return;
    }
    setSaving(true);
    try {
      const startIso = `${trimmedStart}T08:00:00`;
      const endIso = trimmedEnd ? `${trimmedEnd}T08:00:00` : undefined;
      if (editing) {
        await api.updateTreatment(editing.id, {
          name: name.trim(),
          note: note.trim(),
          status,
          startDate: startIso,
          endDate: endIso,
          isProofRequired,
        });
        showToast('Treatment updated.', 'success');
      } else {
        await api.createTreatment({
          conditionId,
          name: name.trim(),
          note: note.trim(),
          status,
          startDate: startIso,
          endDate: endIso,
          isProofRequired,
        });
        showToast('Treatment created.', 'success');
      }
      setFormOpen(false);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to save treatment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async () => {
    if (!deleting) return;
    setSaving(true);
    try {
      await api.deleteTreatment(deleting.id);
      showToast('Treatment deleted.', 'success');
      setDeleting(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to delete treatment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppShell>
      <div className="page-header">
        <div>
          <h1 className="page-title">Courses of Treatment</h1>
          <p className="page-subtitle">Level 2 of the clinical hierarchy: Condition → Treatment → Action</p>
        </div>
        {isDoctor && (
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            <PlusIcon />
            <span>New Treatment</span>
          </button>
        )}
      </div>

      {!canViewClinical ? (
        <div className="notice-box">
          <strong>Access Restricted:</strong> Treatment plans contain clinical PHI and are visible only to the
          patient and their assigned doctor.
        </div>
      ) : (
        <>
          <form className="toolbar" onSubmit={(e) => e.preventDefault()}>
            <div className="field" style={{ flex: 1, minWidth: '180px' }}>
              <label htmlFor="trt-search">Search</label>
              <input
                id="trt-search"
                type="search"
                className="input"
                placeholder="Search treatment name..."
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  setPage(1);
                }}
              />
            </div>

            {isDoctor && (
              <div className="field" style={{ minWidth: '180px' }}>
                <label htmlFor="trt-patient-filter">Patient</label>
                <select
                  id="trt-patient-filter"
                  className="select"
                  value={filterPatientId}
                  onChange={(e) => {
                    setFilterPatientId(e.target.value);
                    setFilterConditionId('All');
                    setPage(1);
                  }}
                >
                  <option value="All">All Patients</option>
                  {patients.map((p) => (
                    <option key={p.id} value={String(p.id)}>
                      {p.name}
                    </option>
                  ))}
                </select>
              </div>
            )}

            <div className="field" style={{ minWidth: '210px' }}>
              <label htmlFor="trt-cond-filter">Condition</label>
              <select
                id="trt-cond-filter"
                className="select"
                value={filterConditionId}
                onChange={(e) => {
                  setFilterConditionId(e.target.value);
                  setPage(1);
                }}
              >
                <option value="All">All Conditions</option>
                {toolbarConditions.map((c) => (
                  <option key={c.id} value={String(c.id)}>
                    {getConditionLabel(c)}
                  </option>
                ))}
              </select>
            </div>

            <div className="field" style={{ minWidth: '170px' }}>
              <label htmlFor="trt-proof-filter">Photo Proof</label>
              <select
                id="trt-proof-filter"
                className="select"
                value={proofFilter}
                onChange={(e) => {
                  setProofFilter(e.target.value);
                  setPage(1);
                }}
              >
                <option value="All">All</option>
                <option value="true">Proof Required</option>
                <option value="false">Optional</option>
              </select>
            </div>
          </form>

          {loading ? (
            <div className="spinner-wrap">
              <div className="spinner" />
              <span>Loading treatments...</span>
            </div>
          ) : items.length === 0 ? (
            <div className="empty-state">No treatments match your filter.</div>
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
                  {(isDoctor || patientNameById.has(item.patientId)) && (
                    <p className="card-meta">
                      <strong>Patient:</strong> {patientNameById.get(item.patientId) || `#${item.patientId}`}
                    </p>
                  )}
                  <p className="card-meta">
                    <strong>Condition:</strong> {item.conditionName || `#${item.conditionId}`}
                  </p>
                  <p className="card-meta">
                    <strong>Dates:</strong> {toDateInputValue(item.startDate)}
                    {item.endDate ? ` → ${toDateInputValue(item.endDate)}` : ' (Ongoing)'}
                  </p>
                  <p className="card-meta">{item.note || 'No notes.'}</p>
                  <div style={{ display: 'flex', gap: '0.5rem', marginTop: '0.5rem' }}>
                    <span className={`badge ${item.isProofRequired ? 'badge-warn' : 'badge-muted'}`}>
                      {item.isProofRequired ? 'Photo Proof Required' : 'Proof Optional'}
                    </span>
                    <span className="badge badge-muted">{item.actionsCount} action(s)</span>
                  </div>
                  <div className="card-actions">
                    <button
                      type="button"
                      className="btn btn-secondary btn-sm"
                      onClick={() =>
                        router.push({
                          pathname: '/actions',
                          params: { treatmentId: String(item.id) },
                        })
                      }
                    >
                      <ActionIcon size={16} />
                      <span>Actions ({item.actionsCount})</span>
                    </button>
                    {isDoctor && (
                      <>
                        <button
                          type="button"
                          className="btn btn-primary btn-sm"
                          onClick={() =>
                            router.push({
                              pathname: '/actions',
                              params: { treatmentId: String(item.id), create: '1' },
                            })
                          }
                        >
                          <PlusIcon />
                          <span>Action</span>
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
        title={editing ? 'Edit Treatment' : 'Create Treatment'}
        onClose={() => setFormOpen(false)}
      >
        <form onSubmit={(e) => void handleSave(e)} className="form-grid">
          {!editing && (
            <>
              {patients.length > 0 && (
                <div className="field">
                  <label htmlFor="trt-modal-patient">Filter by Patient (optional)</label>
                  <select
                    id="trt-modal-patient"
                    className="select"
                    value={modalPatientId}
                    onChange={(e) => {
                      const nextPat = e.target.value;
                      setModalPatientId(nextPat);
                      const nextConds =
                        nextPat === 'All'
                          ? conditions
                          : conditions.filter((c) => c.patientId === Number(nextPat));
                      setConditionId(nextConds[0]?.id ?? 0);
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

              <div className="field">
                <label htmlFor="trt-condition">Condition</label>
                {modalConditions.length === 0 ? (
                  <div className="notice-box" style={{ margin: 0 }}>
                    No conditions found for this selection. Create a condition in the Conditions tab first.
                  </div>
                ) : (
                  <select
                    id="trt-condition"
                    className="select"
                    value={conditionId}
                    onChange={(e) => setConditionId(Number(e.target.value))}
                    required
                  >
                    {modalConditions.map((c) => (
                      <option key={c.id} value={c.id}>
                        {getConditionLabel(c)}
                      </option>
                    ))}
                  </select>
                )}
              </div>
            </>
          )}

          <div className="field">
            <label htmlFor="trt-name">Treatment Name</label>
            <input
              id="trt-name"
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
              <label className="field-inline" htmlFor="trt-status-active">
                <input
                  id="trt-status-active"
                  type="radio"
                  name="trt-status"
                  value="Active"
                  checked={status === 'Active'}
                  onChange={() => setStatus('Active')}
                />
                <span>Active</span>
              </label>
              <label className="field-inline" htmlFor="trt-status-resolved">
                <input
                  id="trt-status-resolved"
                  type="radio"
                  name="trt-status"
                  value="Resolved"
                  checked={status === 'Resolved'}
                  onChange={() => setStatus('Resolved')}
                />
                <span>Resolved</span>
              </label>
            </div>
          </fieldset>

          <div className="form-row-2">
            <div className="field">
              <label htmlFor="trt-start">Start Date (YYYY-MM-DD)</label>
              <input
                id="trt-start"
                type="text"
                inputMode="numeric"
                className="input"
                value={startDate}
                onChange={(e) => setStartDate(e.target.value)}
                placeholder="YYYY-MM-DD"
                pattern="\d{4}-\d{2}-\d{2}"
                maxLength={10}
                title="ISO 8601 date: YYYY-MM-DD"
                required
              />
            </div>
            <div className="field">
              <label htmlFor="trt-end">End Date (YYYY-MM-DD)</label>
              <input
                id="trt-end"
                type="text"
                inputMode="numeric"
                className="input"
                value={endDate}
                onChange={(e) => setEndDate(e.target.value)}
                placeholder="YYYY-MM-DD (optional)"
                pattern="\d{4}-\d{2}-\d{2}"
                maxLength={10}
                title="ISO 8601 date: YYYY-MM-DD"
              />
            </div>
          </div>

          <div className="field-inline">
            <input
              id="trt-proof"
              type="checkbox"
              checked={isProofRequired}
              onChange={(e) => setIsProofRequired(e.target.checked)}
            />
            <label htmlFor="trt-proof">Require photo proof when completing doses</label>
          </div>

          <div className="field">
            <label htmlFor="trt-note">Instructions / Note</label>
            <textarea
              id="trt-note"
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
              disabled={saving || (!editing && modalConditions.length === 0)}
            >
              {saving ? 'Saving...' : 'Save Treatment'}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={Boolean(deleting)}
        title="Delete Treatment"
        onClose={() => setDeleting(null)}
      >
        <p style={{ marginTop: 0 }}>
          Are you sure you want to delete <strong>{deleting?.name}</strong>? All scheduled actions under this treatment
          will be deleted.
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
