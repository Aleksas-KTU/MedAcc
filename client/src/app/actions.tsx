import { useLocalSearchParams } from 'expo-router';
import React, { useCallback, useEffect, useRef, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import {
  CheckIcon,
  CommentIcon,
  EditIcon,
  PlusIcon,
  TrashIcon,
} from '@/components/Icons';
import { Modal } from '@/components/Modal';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError, resolveAssetUrl } from '@/services/api';
import type { ActionDto, CommentDto, DrugDto, PatientDto, TreatmentDto } from '@/types/api';
import {
  formatIsoDate,
  formatIsoDateTime,
  isValidIsoDate,
  isValidIsoTime24,
  splitIsoDateTime,
} from '@/utils/date';

export default function ActionsScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();
  const params = useLocalSearchParams<{ treatmentId?: string; create?: string }>();

  const isDoctor = hasRole('Doctor');
  const isPatient = hasRole('Patient');
  const isAdminOnly = hasRole('Admin') && !isDoctor && !isPatient && !hasRole('Buddy');

  const [items, setItems] = useState<ActionDto[]>([]);
  const [treatments, setTreatments] = useState<TreatmentDto[]>([]);
  const [patients, setPatients] = useState<PatientDto[]>([]);
  const [drugs, setDrugs] = useState<DrugDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);

  const [filterPatientId, setFilterPatientId] = useState('All');
  const [filterTreatmentId, setFilterTreatmentId] = useState(
    params.treatmentId ? String(params.treatmentId) : 'All'
  );
  const [completedFilter, setCompletedFilter] = useState('All');

  // Doctor Create/Edit Modal
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<ActionDto | null>(null);
  const [deleting, setDeleting] = useState<ActionDto | null>(null);
  const [saving, setSaving] = useState(false);

  const [modalPatientId, setModalPatientId] = useState('All');
  const [treatmentId, setTreatmentId] = useState<number>(1);
  const [drugId, setDrugId] = useState<number>(1);
  const [datePart, setDatePart] = useState(() => formatIsoDate(new Date().toISOString()));
  const [timePart, setTimePart] = useState('08:00');
  const [instruction, setInstruction] = useState('');
  const [completed, setCompleted] = useState(false);
  const [fotoProof, setFotoProof] = useState('');
  const autoOpenedRef = useRef(false);

  // Patient Complete/Proof Modal
  const [loggingAction, setLoggingAction] = useState<ActionDto | null>(null);
  const [logCompleted, setLogCompleted] = useState(true);
  const [logProofUrl, setLogProofUrl] = useState('');
  const [uploadingProof, setUploadingProof] = useState(false);
  const [viewingProof, setViewingProof] = useState<ActionDto | null>(null);

  // Comments Modal
  const [commentAction, setCommentAction] = useState<ActionDto | null>(null);
  const [comments, setComments] = useState<CommentDto[]>([]);
  const [commentsLoading, setCommentsLoading] = useState(false);
  const [newCommentText, setNewCommentText] = useState('');
  const [editingCommentId, setEditingCommentId] = useState<number | null>(null);
  const [editingCommentText, setEditingCommentText] = useState('');

  const selectedConditionId =
    filterTreatmentId === 'All'
      ? undefined
      : treatments.find((t) => t.id === Number(filterTreatmentId))?.conditionId;

  const loadData = useCallback(async () => {
    if (!user || isAdminOnly) {
      setLoading(false);
      return;
    }
    setLoading(true);
    try {
      const activePatientFilter = isDoctor && filterPatientId !== 'All' && filterTreatmentId === 'All';
      const [actRes, drugRes, trtRes, patRes] = await Promise.all([
        api.listActions({
          conditionId: selectedConditionId,
          treatmentId: filterTreatmentId === 'All' ? undefined : Number(filterTreatmentId),
          completed: completedFilter,
          page: activePatientFilter ? 1 : page,
          pageSize: activePatientFilter ? 50 : 9,
        }),
        api.listDrugs(1, 50),
        isDoctor || isPatient ? api.listTreatments({ page: 1, pageSize: 50 }) : Promise.resolve(null),
        isDoctor ? api.listPatients(1, 50) : Promise.resolve(null),
      ]);

      const filteredActions = activePatientFilter
        ? actRes.items.filter((a) => a.patientId === Number(filterPatientId))
        : actRes.items;
      setItems(filteredActions);
      setTotalPages(activePatientFilter ? 1 : actRes.totalPages);
      setDrugs(drugRes.items);
      if (trtRes) setTreatments(trtRes.items);
      if (patRes) setPatients(patRes.items);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load medication actions.', 'error');
    } finally {
      setLoading(false);
    }
  }, [user, isAdminOnly, selectedConditionId, filterPatientId, filterTreatmentId, completedFilter, page, isDoctor, isPatient, showToast]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const patientNameById = new Map<number, string>();
  patients.forEach((p) => patientNameById.set(p.id, p.name));

  const getTreatmentLabel = (t: TreatmentDto) => {
    const pName = patientNameById.get(t.patientId);
    return pName ? `${pName} — ${t.name}` : t.name;
  };

  const toolbarTreatments =
    filterPatientId === 'All'
      ? treatments
      : treatments.filter((t) => t.patientId === Number(filterPatientId));

  const modalTreatments =
    modalPatientId === 'All'
      ? treatments
      : treatments.filter((t) => t.patientId === Number(modalPatientId));

  const openCreate = useCallback(() => {
    setEditing(null);
    const selectedTrt =
      filterTreatmentId !== 'All'
        ? treatments.find((t) => t.id === Number(filterTreatmentId))
        : undefined;
    const targetPatient = selectedTrt ? String(selectedTrt.patientId) : filterPatientId;
    const matching =
      targetPatient === 'All'
        ? treatments
        : treatments.filter((t) => t.patientId === Number(targetPatient));
    setModalPatientId(targetPatient);
    setTreatmentId(selectedTrt?.id ?? matching[0]?.id ?? 0);
    setDrugId(drugs[0]?.id ?? 1);
    setDatePart(formatIsoDate(new Date().toISOString()));
    setTimePart('08:00');
    setInstruction('');
    setCompleted(false);
    setFotoProof('');
    setFormOpen(true);
  }, [treatments, drugs, filterTreatmentId, filterPatientId]);

  useEffect(() => {
    if (autoOpenedRef.current || loading || !isDoctor) return;
    if (params.create === '1' && params.treatmentId) {
      autoOpenedRef.current = true;
      const timer = setTimeout(() => {
        openCreate();
      }, 0);
      return () => clearTimeout(timer);
    }
  }, [loading, isDoctor, params.create, params.treatmentId, openCreate]);

  const openEdit = (act: ActionDto) => {
    setEditing(act);
    setTreatmentId(act.courseOfTreatmentId);
    setDrugId(act.drugId ?? drugs[0]?.id ?? 1);
    const parts = splitIsoDateTime(act.date);
    setDatePart(parts.date);
    setTimePart(parts.time);
    setInstruction(act.instruction ?? '');
    setCompleted(act.completed);
    setFotoProof(act.fotoProof ?? '');
    setFormOpen(true);
  };

  const handleSaveDoctor = async (e: React.FormEvent) => {
    e.preventDefault();
    const trimmedDate = datePart.trim();
    const trimmedTime = timePart.trim();
    if (!isValidIsoDate(trimmedDate)) {
      showToast('Enter a valid ISO 8601 date (YYYY-MM-DD).', 'error');
      return;
    }
    if (!isValidIsoTime24(trimmedTime)) {
      showToast('Enter a valid 24-hour time (HH:mm).', 'error');
      return;
    }
    setSaving(true);
    try {
      const isoDate = `${trimmedDate}T${trimmedTime}:00`;
      if (editing) {
        await api.updateAction(editing.id, {
          drugId,
          date: isoDate,
          completed,
          instruction: instruction.trim(),
          fotoProof: fotoProof.trim() || null,
        });
        showToast('Medication action updated.', 'success');
      } else {
        const trt = treatments.find((t) => t.id === treatmentId);
        await api.createAction({
          conditionId: trt?.conditionId,
          courseOfTreatmentId: treatmentId,
          drugId,
          date: isoDate,
          completed,
          instruction: instruction.trim(),
          fotoProof: fotoProof.trim() || undefined,
        });
        showToast('Medication action scheduled.', 'success');
      }
      setFormOpen(false);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to save action.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async () => {
    if (!deleting) return;
    setSaving(true);
    try {
      await api.deleteAction(deleting.id);
      showToast('Medication action deleted.', 'success');
      setDeleting(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to delete action.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const openLogModal = (act: ActionDto) => {
    setLoggingAction(act);
    setLogCompleted(true);
    setLogProofUrl(act.fotoProof || '');
  };

  const handleProofFileChange = async (e: React.ChangeEvent<HTMLInputElement>) => {
    const file = e.target.files?.[0];
    if (!file) return;
    setUploadingProof(true);
    try {
      const uploaded = await api.uploadProofPhoto(file);
      setLogProofUrl(uploaded.url);
      showToast('Photo uploaded.', 'success');
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to upload photo.', 'error');
    } finally {
      setUploadingProof(false);
      e.target.value = '';
    }
  };

  const handleSavePatientLog = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!loggingAction) return;
    setSaving(true);
    try {
      await api.updateAction(loggingAction.id, {
        drugId: loggingAction.drugId,
        date: loggingAction.date,
        completed: logCompleted,
        instruction: loggingAction.instruction || '',
        fotoProof: logProofUrl.trim() || null,
      });
      showToast('Dose completion saved.', 'success');
      setLoggingAction(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to update dose status.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const openComments = async (act: ActionDto) => {
    setCommentAction(act);
    setNewCommentText('');
    setEditingCommentId(null);
    setCommentsLoading(true);
    try {
      const res = await api.listComments(act.id);
      setComments(res.items);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load comments.', 'error');
    } finally {
      setCommentsLoading(false);
    }
  };

  const handleAddComment = async (e: React.FormEvent) => {
    e.preventDefault();
    if (!commentAction || !newCommentText.trim()) return;
    setSaving(true);
    try {
      await api.createComment(commentAction.id, newCommentText.trim());
      setNewCommentText('');
      const res = await api.listComments(commentAction.id);
      setComments(res.items);
      showToast('Comment added.', 'success');
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to add comment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleSaveCommentEdit = async (commentId: number) => {
    if (!commentAction || !editingCommentText.trim()) return;
    setSaving(true);
    try {
      await api.updateComment(commentId, editingCommentText.trim());
      setEditingCommentId(null);
      const res = await api.listComments(commentAction.id);
      setComments(res.items);
      showToast('Comment updated.', 'success');
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to update comment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleDeleteComment = async (commentId: number) => {
    if (!commentAction) return;
    setSaving(true);
    try {
      await api.deleteComment(commentId);
      const res = await api.listComments(commentAction.id);
      setComments(res.items);
      showToast('Comment deleted.', 'success');
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to delete comment.', 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppShell>
      <div className="page-header">
        <div>
          <h1 className="page-title">Medication Actions</h1>
          <p className="page-subtitle">Level 3 of the clinical hierarchy: Condition → Treatment → Action</p>
        </div>
        {isDoctor && (
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            <PlusIcon />
            <span>Schedule Action</span>
          </button>
        )}
      </div>

      {isAdminOnly ? (
        <div className="notice-box">
          <strong>Separation of Duties Active:</strong> Patient medication schedules and adherence records are private
          to the patient, their assigned doctor, and their designated accountability buddy.
        </div>
      ) : (
        <>
          <form className="toolbar" onSubmit={(e) => e.preventDefault()}>
            {isDoctor && patients.length > 0 && (
              <div className="field" style={{ minWidth: '180px' }}>
                <label htmlFor="act-patient-filter">Patient</label>
                <select
                  id="act-patient-filter"
                  className="select"
                  value={filterPatientId}
                  onChange={(e) => {
                    setFilterPatientId(e.target.value);
                    setFilterTreatmentId('All');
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

            {treatments.length > 0 && (
              <div className="field" style={{ flex: 1, minWidth: '220px' }}>
                <label htmlFor="act-trt-filter">Course of Treatment</label>
                <select
                  id="act-trt-filter"
                  className="select"
                  value={filterTreatmentId}
                  onChange={(e) => {
                    setFilterTreatmentId(e.target.value);
                    setPage(1);
                  }}
                >
                  <option value="All">All Treatments</option>
                  {toolbarTreatments.map((t) => (
                    <option key={t.id} value={String(t.id)}>
                      {getTreatmentLabel(t)}
                    </option>
                  ))}
                </select>
              </div>
            )}

            <div className="field" style={{ minWidth: '170px' }}>
              <label htmlFor="act-comp-filter">Completion Status</label>
              <select
                id="act-comp-filter"
                className="select"
                value={completedFilter}
                onChange={(e) => {
                  setCompletedFilter(e.target.value);
                  setPage(1);
                }}
              >
                <option value="All">All</option>
                <option value="false">Pending</option>
                <option value="true">Completed</option>
              </select>
            </div>
          </form>

          {loading ? (
            <div className="spinner-wrap">
              <div className="spinner" />
              <span>Loading scheduled actions...</span>
            </div>
          ) : items.length === 0 ? (
            <div className="empty-state">No medication actions match your filter.</div>
          ) : (
            <div className="grid-cards">
              {items.map((act) => (
                <article key={act.id} className="card">
                  <div className="card-title-row">
                    <h2 className="card-title">{act.drugName || 'Medication Dose'}</h2>
                    <span className={`badge ${act.completed ? 'badge-resolved' : 'badge-warn'}`}>
                      {act.completed ? 'Completed' : 'Pending'}
                    </span>
                  </div>
                  {(isDoctor || patientNameById.has(act.patientId)) && (
                    <p className="card-meta">
                      <strong>Patient:</strong> {patientNameById.get(act.patientId) || `#${act.patientId}`}
                    </p>
                  )}
                  <p className="card-meta">
                    <strong>Treatment:</strong> {act.courseOfTreatmentName || `#${act.courseOfTreatmentId}`}
                  </p>
                  <p className="card-meta">
                    <strong>Scheduled:</strong> {formatIsoDateTime(act.date)}
                  </p>
                  <p className="card-meta">{act.instruction || 'No instructions.'}</p>
                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: '0.4rem', marginTop: '0.5rem' }}>
                    {act.isProofRequired && (
                      <span className="badge badge-warn">Proof Required</span>
                    )}
                    {act.fotoProof && (
                      <span className="badge badge-active">Proof Attached</span>
                    )}
                    <span className="badge badge-muted">{act.commentsCount} comment(s)</span>
                  </div>

                  <div className="card-actions">
                    {isPatient && !isDoctor && (
                      <button type="button" className="btn btn-primary btn-sm" onClick={() => openLogModal(act)}>
                        <CheckIcon />
                        <span>{act.completed ? 'Update Proof' : 'Log Dose'}</span>
                      </button>
                    )}

                    {act.fotoProof && (
                      <button
                        type="button"
                        className="btn btn-secondary btn-sm"
                        onClick={() => setViewingProof(act)}
                      >
                        <span>View Proof</span>
                      </button>
                    )}

                    <button type="button" className="btn btn-secondary btn-sm" onClick={() => void openComments(act)}>
                      <CommentIcon />
                      <span>Comments ({act.commentsCount})</span>
                    </button>

                    {isDoctor && (
                      <>
                        <button type="button" className="btn btn-secondary btn-sm" onClick={() => openEdit(act)}>
                          <EditIcon />
                          <span>Edit</span>
                        </button>
                        <button type="button" className="btn btn-danger btn-sm" onClick={() => setDeleting(act)}>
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

      {/* Doctor Schedule / Edit Modal */}
      <Modal
        open={formOpen}
        title={editing ? 'Edit Scheduled Action' : 'Schedule Medication Action'}
        onClose={() => setFormOpen(false)}
      >
        <form onSubmit={(e) => void handleSaveDoctor(e)} className="form-grid">
          {!editing && (
            <>
              {patients.length > 0 && (
                <div className="field">
                  <label htmlFor="act-modal-patient">Filter by Patient (optional)</label>
                  <select
                    id="act-modal-patient"
                    className="select"
                    value={modalPatientId}
                    onChange={(e) => {
                      const nextPat = e.target.value;
                      setModalPatientId(nextPat);
                      const nextTrts =
                        nextPat === 'All'
                          ? treatments
                          : treatments.filter((t) => t.patientId === Number(nextPat));
                      setTreatmentId(nextTrts[0]?.id ?? 0);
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
                <label htmlFor="act-trt">Course of Treatment</label>
                {modalTreatments.length === 0 ? (
                  <div className="notice-box" style={{ margin: 0 }}>
                    No treatments found for this selection. Create a treatment in the Treatments tab first.
                  </div>
                ) : (
                  <select
                    id="act-trt"
                    className="select"
                    value={treatmentId}
                    onChange={(e) => setTreatmentId(Number(e.target.value))}
                    required
                  >
                    {modalTreatments.map((t) => (
                      <option key={t.id} value={t.id}>
                        {getTreatmentLabel(t)}
                      </option>
                    ))}
                  </select>
                )}
              </div>
            </>
          )}

          <div className="field">
            <label htmlFor="act-drug">Drug</label>
            <select
              id="act-drug"
              className="select"
              value={drugId}
              onChange={(e) => setDrugId(Number(e.target.value))}
              required
            >
              {drugs.map((d) => (
                <option key={d.id} value={d.id}>
                  {d.name}
                </option>
              ))}
            </select>
          </div>

          <div className="form-row-2">
            <div className="field">
              <label htmlFor="act-date">Date (YYYY-MM-DD)</label>
              <input
                id="act-date"
                type="text"
                inputMode="numeric"
                className="input"
                value={datePart}
                onChange={(e) => setDatePart(e.target.value)}
                placeholder="YYYY-MM-DD"
                pattern="\d{4}-\d{2}-\d{2}"
                maxLength={10}
                title="ISO 8601 date: YYYY-MM-DD"
                required
              />
            </div>
            <div className="field">
              <label htmlFor="act-time">Time (24h HH:mm)</label>
              <input
                id="act-time"
                type="text"
                inputMode="numeric"
                className="input"
                value={timePart}
                onChange={(e) => setTimePart(e.target.value)}
                placeholder="HH:mm"
                pattern="([01]\d|2[0-3]):[0-5]\d"
                maxLength={5}
                title="24-hour clock: HH:mm (00:00–23:59)"
                required
              />
            </div>
          </div>

          <div className="field">
            <label htmlFor="act-inst">Clinical Instruction</label>
            <textarea
              id="act-inst"
              className="textarea"
              minLength={3}
              value={instruction}
              onChange={(e) => setInstruction(e.target.value)}
              required
            />
          </div>

          <div className="field-inline">
            <input
              id="act-comp"
              type="checkbox"
              checked={completed}
              onChange={(e) => setCompleted(e.target.checked)}
            />
            <label htmlFor="act-comp">Mark as completed</label>
          </div>

          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setFormOpen(false)}>
              Cancel
            </button>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={saving || (!editing && modalTreatments.length === 0)}
            >
              {saving ? 'Saving...' : 'Save Action'}
            </button>
          </div>
        </form>
      </Modal>

      {/* Patient Log Dose + Proof Modal */}
      <Modal
        open={Boolean(loggingAction)}
        title="Log Dose & Photo Proof"
        onClose={() => setLoggingAction(null)}
      >
        <form onSubmit={(e) => void handleSavePatientLog(e)} className="form-grid">
          <p className="card-meta" style={{ margin: 0 }}>
            <strong>Medication:</strong> {loggingAction?.drugName || 'Scheduled Dose'}
          </p>
          <p className="card-meta" style={{ margin: 0 }}>
            <strong>Instruction:</strong> {loggingAction?.instruction}
          </p>

          <div className="field-inline">
            <input
              id="log-completed"
              type="checkbox"
              checked={logCompleted}
              onChange={(e) => setLogCompleted(e.target.checked)}
            />
            <label htmlFor="log-completed">I have taken this dose</label>
          </div>

          <div className="field">
            <label htmlFor="log-proof-file">
              Upload Photo Proof {loggingAction?.isProofRequired ? '(Required for this treatment)' : '(Optional)'}
            </label>
            <input
              id="log-proof-file"
              type="file"
              accept="image/*"
              className="input"
              onChange={(e) => void handleProofFileChange(e)}
              disabled={uploadingProof}
            />
            {uploadingProof && <span className="card-meta">Uploading photo...</span>}
          </div>

          <div className="field">
            <label htmlFor="log-proof-url">Or paste Photo URL</label>
            <input
              id="log-proof-url"
              type="text"
              className="input"
              value={logProofUrl}
              onChange={(e) => setLogProofUrl(e.target.value)}
              placeholder="Upload a photo above or paste https://..."
              required={Boolean(loggingAction?.isProofRequired && logCompleted)}
            />
          </div>

          {logProofUrl.trim() && (
            <div>
              <span className="card-meta">Proof preview:</span>
              <img
                src={resolveAssetUrl(logProofUrl)}
                alt="Medication proof preview"
                className="responsive-img"
                style={{ maxHeight: '220px', objectFit: 'contain', marginTop: '0.35rem', border: '1px solid #cbd5e1' }}
              />
            </div>
          )}

          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setLoggingAction(null)}>
              Cancel
            </button>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={saving || uploadingProof}
            >
              {saving ? 'Saving...' : 'Confirm Dose'}
            </button>
          </div>
        </form>
      </Modal>

      {/* Proof Viewer Modal */}
      <Modal
        open={Boolean(viewingProof)}
        title={`Photo Proof — ${viewingProof?.drugName || 'Medication Dose'}`}
        onClose={() => setViewingProof(null)}
      >
        {viewingProof && (
          <div className="form-grid">
            <p className="card-meta" style={{ margin: 0 }}>
              <strong>Scheduled:</strong> {formatIsoDateTime(viewingProof.date)}
            </p>
            <img
              src={resolveAssetUrl(viewingProof.fotoProof)}
              alt={`Dose proof for ${viewingProof.drugName || 'action'}`}
              className="responsive-img"
              style={{ maxHeight: '360px', objectFit: 'contain', border: '1px solid #cbd5e1' }}
            />
            <div className="dialog-footer">
              <button type="button" className="btn btn-secondary" onClick={() => setViewingProof(null)}>
                Close
              </button>
            </div>
          </div>
        )}
      </Modal>

      {/* Comments Modal */}
      <Modal
        open={Boolean(commentAction)}
        title={`Comments — ${commentAction?.drugName || 'Action'}`}
        onClose={() => setCommentAction(null)}
      >
        {commentsLoading ? (
          <div className="spinner-wrap" style={{ padding: '1.5rem' }}>
            <div className="spinner" />
            <span>Loading comments...</span>
          </div>
        ) : (
          <div className="form-grid">
            {comments.length === 0 ? (
              <p className="card-meta">No comments yet.</p>
            ) : (
              comments.map((c) => {
                const isOwn = c.authorUserId === user?.id;
                return (
                  <div
                    key={c.id}
                    style={{
                      padding: '0.75rem',
                      border: '1px solid #e2e8f0',
                      borderRadius: '8px',
                      backgroundColor: '#f8fafc',
                    }}
                  >
                    <div style={{ display: 'flex', justifyContent: 'space-between', fontSize: '0.8rem', color: '#475569' }}>
                      <strong>{c.authorName || 'User'}</strong>
                      <span>{formatIsoDateTime(c.date)}</span>
                    </div>
                    {editingCommentId === c.id ? (
                      <div className="form-grid" style={{ marginTop: '0.5rem' }}>
                        <textarea
                          className="textarea"
                          value={editingCommentText}
                          onChange={(e) => setEditingCommentText(e.target.value)}
                        />
                        <div style={{ display: 'flex', gap: '0.4rem' }}>
                          <button
                            type="button"
                            className="btn btn-primary btn-sm"
                            disabled={saving}
                            onClick={() => void handleSaveCommentEdit(c.id)}
                          >
                            Save
                          </button>
                          <button
                            type="button"
                            className="btn btn-secondary btn-sm"
                            onClick={() => setEditingCommentId(null)}
                          >
                            Cancel
                          </button>
                        </div>
                      </div>
                    ) : (
                      <>
                        <p style={{ margin: '0.35rem 0 0', fontSize: '0.92rem' }}>{c.textComment}</p>
                        {isOwn && (
                          <div style={{ display: 'flex', gap: '0.4rem', marginTop: '0.5rem' }}>
                            <button
                              type="button"
                              className="btn btn-secondary btn-sm"
                              onClick={() => {
                                setEditingCommentId(c.id);
                                setEditingCommentText(c.textComment);
                              }}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="btn btn-danger btn-sm"
                              disabled={saving}
                              onClick={() => void handleDeleteComment(c.id)}
                            >
                              Delete
                            </button>
                          </div>
                        )}
                      </>
                    )}
                  </div>
                );
              })
            )}

            <form onSubmit={(e) => void handleAddComment(e)} className="form-grid" style={{ marginTop: '0.5rem' }}>
              <div className="field">
                <label htmlFor="new-comment">Add Comment</label>
                <textarea
                  id="new-comment"
                  className="textarea"
                  minLength={2}
                  value={newCommentText}
                  onChange={(e) => setNewCommentText(e.target.value)}
                  placeholder="Write a note about this dose..."
                  required
                />
              </div>
              <div className="dialog-footer">
                <button type="button" className="btn btn-secondary" onClick={() => setCommentAction(null)}>
                  Close
                </button>
                <button
              type="submit"
              className="btn btn-primary"
              disabled={saving || (!editing && modalTreatments.length === 0)}
            >
                  {saving ? 'Posting...' : 'Post Comment'}
                </button>
              </div>
            </form>
          </div>
        )}
      </Modal>

      {/* Delete Confirmation Modal */}
      <Modal
        open={Boolean(deleting)}
        title="Delete Medication Action"
        onClose={() => setDeleting(null)}
      >
        <p style={{ marginTop: 0 }}>
          Delete scheduled action for <strong>{deleting?.drugName || `#${deleting?.id}`}</strong>?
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
