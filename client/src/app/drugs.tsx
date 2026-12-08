import React, { useCallback, useEffect, useState } from 'react';

import { AppShell } from '@/components/AppShell';
import { EditIcon, PlusIcon, TrashIcon } from '@/components/Icons';
import { Modal } from '@/components/Modal';
import { useAuth } from '@/context/AuthContext';
import { useToast } from '@/context/ToastContext';
import { api, ApiError } from '@/services/api';
import type { DrugDto } from '@/types/api';

export default function DrugsScreen() {
  const { user, hasRole } = useAuth();
  const { showToast } = useToast();

  const canManageDrugs = hasRole('Doctor') || hasRole('Admin');

  const [items, setItems] = useState<DrugDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [page, setPage] = useState(1);
  const [totalPages, setTotalPages] = useState(1);
  const [search, setSearch] = useState('');

  // Modal state
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<DrugDto | null>(null);
  const [deleting, setDeleting] = useState<DrugDto | null>(null);
  const [saving, setSaving] = useState(false);

  const [name, setName] = useState('');
  const [makeUp, setMakeUp] = useState('');

  const loadData = useCallback(async () => {
    if (!user) return;
    setLoading(true);
    try {
      const res = await api.listDrugs(page, 9, search);
      setItems(res.items);
      setTotalPages(res.totalPages);
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to load drugs.', 'error');
    } finally {
      setLoading(false);
    }
  }, [user, page, search, showToast]);

  useEffect(() => {
    const timer = setTimeout(() => {
      void loadData();
    }, 0);
    return () => clearTimeout(timer);
  }, [loadData]);

  const openCreate = () => {
    setEditing(null);
    setName('');
    setMakeUp('');
    setFormOpen(true);
  };

  const openEdit = (item: DrugDto) => {
    setEditing(item);
    setName(item.name);
    setMakeUp(item.makeUp ?? '');
    setFormOpen(true);
  };

  const handleSave = async (e: React.FormEvent) => {
    e.preventDefault();
    setSaving(true);
    try {
      if (editing) {
        await api.updateDrug(editing.id, { name: name.trim(), makeUp: makeUp.trim() });
        showToast('Drug updated.', 'success');
      } else {
        await api.createDrug({ name: name.trim(), makeUp: makeUp.trim() });
        showToast('Drug added to catalog.', 'success');
      }
      setFormOpen(false);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to save drug.', 'error');
    } finally {
      setSaving(false);
    }
  };

  const handleDelete = async () => {
    if (!deleting) return;
    setSaving(true);
    try {
      await api.deleteDrug(deleting.id);
      showToast('Drug removed from catalog.', 'success');
      setDeleting(null);
      await loadData();
    } catch (err) {
      showToast(err instanceof ApiError ? err.detail : 'Failed to delete drug.', 'error');
    } finally {
      setSaving(false);
    }
  };

  return (
    <AppShell>
      <div className="page-header">
        <div>
          <h1 className="page-title">Pharmaceutical Drug Catalog</h1>
          <p className="page-subtitle">Reference catalog of medications and active compositions</p>
        </div>
        {canManageDrugs && (
          <button type="button" className="btn btn-primary" onClick={openCreate}>
            <PlusIcon />
            <span>Add Drug</span>
          </button>
        )}
      </div>

      <form className="toolbar" onSubmit={(e) => e.preventDefault()}>
        <div className="field" style={{ flex: 1, minWidth: '220px' }}>
          <label htmlFor="drug-search">Search Catalog</label>
          <input
            id="drug-search"
            type="search"
            className="input"
            placeholder="Search drug name or active ingredient..."
            value={search}
            onChange={(e) => {
              setSearch(e.target.value);
              setPage(1);
            }}
          />
        </div>
      </form>

      {loading ? (
        <div className="spinner-wrap">
          <div className="spinner" />
          <span>Loading drug catalog...</span>
        </div>
      ) : items.length === 0 ? (
        <div className="empty-state">No drugs match your search.</div>
      ) : (
        <div className="grid-cards">
          {items.map((item) => (
            <article key={item.id} className="card">
              <div className="card-title-row">
                <h2 className="card-title">{item.name}</h2>
                <span className="badge badge-muted">#{item.id}</span>
              </div>
              <p className="card-meta">{item.makeUp || 'No composition specified.'}</p>
              {canManageDrugs && (
                <div className="card-actions">
                  <button type="button" className="btn btn-secondary btn-sm" onClick={() => openEdit(item)}>
                    <EditIcon />
                    <span>Edit</span>
                  </button>
                  <button type="button" className="btn btn-danger btn-sm" onClick={() => setDeleting(item)}>
                    <TrashIcon />
                    <span>Delete</span>
                  </button>
                </div>
              )}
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

      <Modal
        open={formOpen}
        title={editing ? 'Edit Drug' : 'Add Drug'}
        onClose={() => setFormOpen(false)}
      >
        <form onSubmit={(e) => void handleSave(e)} className="form-grid">
          <div className="field">
            <label htmlFor="drug-name">Drug Name</label>
            <input
              id="drug-name"
              type="text"
              className="input"
              minLength={2}
              value={name}
              onChange={(e) => setName(e.target.value)}
              required
            />
          </div>

          <div className="field">
            <label htmlFor="drug-makeup">Composition (MakeUp)</label>
            <textarea
              id="drug-makeup"
              className="textarea"
              minLength={3}
              value={makeUp}
              onChange={(e) => setMakeUp(e.target.value)}
              required
            />
          </div>

          <div className="dialog-footer">
            <button type="button" className="btn btn-secondary" onClick={() => setFormOpen(false)}>
              Cancel
            </button>
            <button type="submit" className="btn btn-primary" disabled={saving}>
              {saving ? 'Saving...' : 'Save Drug'}
            </button>
          </div>
        </form>
      </Modal>

      <Modal
        open={Boolean(deleting)}
        title="Delete Drug"
        onClose={() => setDeleting(null)}
      >
        <p style={{ marginTop: 0 }}>
          Remove <strong>{deleting?.name}</strong> from the pharmaceutical catalog?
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
