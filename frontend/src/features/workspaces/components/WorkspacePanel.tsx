import { Plus, Users } from 'lucide-react'
import { useForm } from 'react-hook-form'
import type { ReactNode } from 'react'
import type { WorkspaceDetail, WorkspaceInvitation, WorkspaceSummary } from '../../../shared/types'

export type WorkspaceValues = { name: string; description?: string }
type InvitationAction = 'accept' | 'reject'

interface WorkspacePanelProps {
  children: ReactNode
  invitations: WorkspaceInvitation[] | undefined
  isLoading: boolean
  onCreate: (values: WorkspaceValues) => void
  onUpdateWorkspace: (values: WorkspaceValues) => void
  onTransferOwnership: (newOwnerUserId: string) => void
  onSelectWorkspace: (workspaceId: string) => void
  onRespondToInvitation: (invitationId: string, action: InvitationAction) => void
  activeWorkspaceId: string | null
  workspaceDetail: WorkspaceDetail | undefined
  workspaceError: Error | null
  signedIn: boolean
  workspaces: WorkspaceSummary[] | undefined
}

export function WorkspacePanel({
  children,
  invitations,
  isLoading,
  onCreate,
  onUpdateWorkspace,
  onTransferOwnership,
  onSelectWorkspace,
  onRespondToInvitation,
  activeWorkspaceId,
  workspaceDetail,
  workspaceError,
  signedIn,
  workspaces,
}: WorkspacePanelProps) {
  return (
    <section className="card workspace-panel">
      <div className="panel-header">
        <div className="panel-icon">
          <Users aria-hidden="true" size={18} />
        </div>
        <div>
          <p className="eyebrow smaller">Workspaces</p>
          <h2>Team organization</h2>
        </div>
      </div>

      {!signedIn ? (
        <p className="empty-state">
          Sign in to view your workspaces and start creating a team space.
        </p>
      ) : (
        <>
          {workspaceError ? <p className="alert alert-danger" role="alert">{workspaceError.message}</p> : null}
          {invitations && invitations.length > 0 ? (
            <div className="invitation-list mb-4">
              <h3 className="mb-3">Pending invitations</h3>
              {invitations.map((invitation) => (
                <div key={invitation.id} className="workspace-item">
                  <div>
                    <h4>{invitation.role}</h4>
                    <p>{invitation.email}</p>
                  </div>
                  <div className="d-flex gap-2">
                    <button
                      type="button"
                      className="btn btn-sm btn-primary"
                      onClick={() => onRespondToInvitation(invitation.id, 'accept')}
                    >
                      Accept
                    </button>
                    <button
                      type="button"
                      className="btn btn-sm btn-outline-secondary"
                      onClick={() => onRespondToInvitation(invitation.id, 'reject')}
                    >
                      Reject
                    </button>
                  </div>
                </div>
              ))}
            </div>
          ) : null}

          {children}

          {isLoading ? <p className="empty-state">Loading workspaces…</p> : null}
          {workspaces && workspaces.length > 0 ? (
            <div className="workspace-list">
              {workspaces.map((workspace) => (
                <div key={workspace.id} className="workspace-item">
                  <div>
                    <h3>{workspace.name}</h3>
                    <p>{workspace.slug}</p>
                  </div>
                  <span className="workspace-role">{workspace.userRole}</span>
                </div>
              ))}
            </div>
          ) : null}

          {!isLoading && (!workspaces || workspaces.length === 0) ? (
            <p className="empty-state">No workspaces yet. Create your first team space.</p>
          ) : null}
          <div className="workspace-cta mt-4">
            <h3>Create workspace</h3>
            <CreateWorkspaceForm onSubmit={onCreate} />
          </div>

          {workspaces && workspaces.length > 0 ? (
            <div className="mt-4">
              <label className="form-label" htmlFor="active-workspace">Active workspace</label>
              <select
                id="active-workspace"
                className="form-select"
                value={activeWorkspaceId ?? ''}
                onChange={(event) => onSelectWorkspace(event.target.value)}
              >
                {workspaces.map((workspace) => (
                  <option key={workspace.id} value={workspace.id}>{workspace.name}</option>
                ))}
              </select>
            </div>
          ) : null}

          {workspaceDetail && ['Owner', 'Administrator'].includes(workspaceDetail.userRole) ? (
            <WorkspaceSettingsForm
              key={workspaceDetail.id}
              initialName={workspaceDetail.name}
              initialDescription={workspaceDetail.description ?? ''}
              onSubmit={onUpdateWorkspace}
            />
          ) : null}

          {workspaceDetail?.userRole === 'Owner' ? (
            <TransferOwnershipForm
              members={workspaceDetail.members.filter((member) => member.userId !== workspaceDetail.ownerId)}
              onSubmit={onTransferOwnership}
            />
          ) : null}
        </>
      )}
    </section>
  )
}

function WorkspaceSettingsForm({
  initialName,
  initialDescription,
  onSubmit,
}: {
  initialName: string
  initialDescription: string
  onSubmit: (values: WorkspaceValues) => void
}) {
  const form = useForm({ defaultValues: { name: initialName, description: initialDescription } })

  return (
    <form className="workspace-form mt-4" onSubmit={form.handleSubmit((values) => onSubmit(values))}>
      <h3>Workspace settings</h3>
      <div className="form-floating mb-3">
        <input id="workspace-settings-name" className="form-control" {...form.register('name')} />
        <label htmlFor="workspace-settings-name">Workspace name</label>
      </div>
      <div className="form-floating mb-3">
        <textarea id="workspace-settings-description" className="form-control" {...form.register('description')} />
        <label htmlFor="workspace-settings-description">Description</label>
      </div>
      <button type="submit" className="btn btn-outline-primary">Save workspace</button>
    </form>
  )
}

function TransferOwnershipForm({
  members,
  onSubmit,
}: {
  members: WorkspaceDetail['members']
  onSubmit: (newOwnerUserId: string) => void
}) {
  const form = useForm<{ newOwnerUserId: string }>({ defaultValues: { newOwnerUserId: '' } })

  if (members.length === 0) {
    return null
  }

  return (
    <form className="workspace-form mt-4" onSubmit={form.handleSubmit(({ newOwnerUserId }) => onSubmit(newOwnerUserId))}>
      <h3>Transfer ownership</h3>
      <div className="mb-3">
        <label className="form-label" htmlFor="workspace-new-owner">New owner</label>
        <select id="workspace-new-owner" className="form-select" required {...form.register('newOwnerUserId')}>
          <option value="">Select a workspace member</option>
          {members.map((member) => (
            <option key={member.userId} value={member.userId}>
              {member.firstName} {member.lastName} ({member.email})
            </option>
          ))}
        </select>
      </div>
      <button type="submit" className="btn btn-outline-danger">Transfer ownership</button>
    </form>
  )
}

function CreateWorkspaceForm({ onSubmit }: { onSubmit: (values: WorkspaceValues) => void }) {
  const form = useForm({ defaultValues: { name: '', description: '' } })

  return (
    <form
      className="workspace-form"
      onSubmit={form.handleSubmit((values) => {
        onSubmit({
          name: values.name,
          description: values.description?.trim() || undefined,
        })
      })}
    >
      <div className="form-floating mb-3">
        <input id="workspace-name" className="form-control" {...form.register('name')} placeholder="Workspace name" />
        <label htmlFor="workspace-name">Workspace name</label>
      </div>
      <div className="form-floating mb-3">
        <textarea
          id="workspace-description"
          className="form-control"
          {...form.register('description')}
          placeholder="Optional description"
          rows={3}
        />
        <label htmlFor="workspace-description">Description</label>
      </div>
      <button type="submit" className="btn btn-primary w-100">
        <Plus aria-hidden="true" size={15} />
        Create workspace
      </button>
    </form>
  )
}
