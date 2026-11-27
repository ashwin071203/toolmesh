import { useMutation, useQueryClient } from '@tanstack/react-query'
import { Send, Trash2, Users } from 'lucide-react'
import { useState } from 'react'
import { useForm } from 'react-hook-form'
import { getErrorMessage } from '../../../shared/apiError'
import type { WorkspaceDetail } from '../../../shared/types'
import {
  inviteWorkspaceMember,
  removeWorkspaceMember,
  updateWorkspaceMemberRole,
  workspaceRoles,
} from '../services/workspaces'
import type { AssignableWorkspaceRole } from '../services/workspaces'

interface TeamPanelProps {
  token: string
  workspace: WorkspaceDetail
  currentUserId: string | null
}

/** Team management: invite people, change their role, or remove them. */
export function TeamPanel({ token, workspace, currentUserId }: TeamPanelProps) {
  const queryClient = useQueryClient()
  const canManage = ['Owner', 'Administrator'].includes(workspace.userRole)
  const [message, setMessage] = useState<string | null>(null)
  const [error, setError] = useState<string | null>(null)
  const form = useForm<{ email: string; role: AssignableWorkspaceRole }>({
    defaultValues: { email: '', role: 'Member' },
  })

  const refresh = () => queryClient.invalidateQueries({ queryKey: ['workspace'] })
  const report = (ok: string) => ({
    onSuccess: () => {
      setError(null)
      setMessage(ok)
      void refresh()
    },
    onError: (reason: unknown) => {
      setMessage(null)
      setError(getErrorMessage(reason, 'The change could not be saved.'))
    },
  })

  const invite = useMutation({
    mutationFn: (values: { email: string; role: AssignableWorkspaceRole }) =>
      inviteWorkspaceMember(token, workspace.id, { email: values.email.trim(), role: values.role }),
    ...report('Invitation sent. The person will see it under Workspaces after signing in.'),
  })
  const changeRole = useMutation({
    mutationFn: ({ userId, role }: { userId: string; role: AssignableWorkspaceRole }) =>
      updateWorkspaceMemberRole(token, workspace.id, userId, role),
    ...report('Role updated.'),
  })
  const remove = useMutation({
    mutationFn: (userId: string) => removeWorkspaceMember(token, workspace.id, userId),
    ...report('Member removed.'),
  })

  return (
    <section className="integration-list mt-4" aria-labelledby="team-heading">
      <div className="panel-header">
        <div className="panel-icon">
          <Users aria-hidden="true" size={18} />
        </div>
        <div>
          <p className="eyebrow smaller">Team</p>
          <h2 id="team-heading">Members of {workspace.name}</h2>
        </div>
      </div>

      {error ? <p className="alert alert-danger" role="alert">{error}</p> : null}
      {message ? <p className="alert alert-success" role="status">{message}</p> : null}

      {canManage ? (
        <form
          className="row g-2 align-items-end mb-4"
          onSubmit={form.handleSubmit((values) => invite.mutate(values, { onSuccess: () => form.reset() }))}
        >
          <div className="col-md-6">
            <label className="form-label" htmlFor="invite-email">Invite by email</label>
            <input
              id="invite-email"
              type="email"
              required
              className="form-control"
              placeholder="colleague@company.com"
              {...form.register('email', { required: true })}
            />
          </div>
          <div className="col-md-3">
            <label className="form-label" htmlFor="invite-role">Role</label>
            <select id="invite-role" className="form-select" {...form.register('role')}>
              {workspaceRoles.map((role) => (
                <option key={role} value={role}>{role}</option>
              ))}
            </select>
          </div>
          <div className="col-md-3">
            <button type="submit" className="btn btn-primary w-100 d-inline-flex align-items-center justify-content-center gap-2" disabled={invite.isPending}>
              <Send size={15} aria-hidden="true" /> {invite.isPending ? 'Sending…' : 'Send invite'}
            </button>
          </div>
        </form>
      ) : (
        <p className="text-secondary small">Only owners and administrators can invite or manage members.</p>
      )}

      <div className="table-responsive">
        <table className="table align-middle mb-0">
          <thead>
            <tr>
              <th scope="col">Member</th>
              <th scope="col">Role</th>
              <th scope="col">Joined</th>
              <th scope="col" className="text-end">Actions</th>
            </tr>
          </thead>
          <tbody>
            {workspace.members.map((member) => {
              const isOwner = member.userId === workspace.ownerId
              const isSelf = member.userId === currentUserId
              const editable = canManage && !isOwner && !isSelf
              return (
                <tr key={member.userId}>
                  <td>
                    <div className="fw-semibold">
                      {member.firstName} {member.lastName}
                      {isSelf ? <span className="text-secondary fw-normal"> (you)</span> : null}
                    </div>
                    <div className="small text-secondary">{member.email}</div>
                  </td>
                  <td style={{ minWidth: 160 }}>
                    {editable ? (
                      <select
                        aria-label={`Role for ${member.email}`}
                        className="form-select form-select-sm"
                        value={member.role}
                        disabled={changeRole.isPending}
                        onChange={(event) =>
                          changeRole.mutate({ userId: member.userId, role: event.target.value as AssignableWorkspaceRole })
                        }
                      >
                        {workspaceRoles.map((role) => (
                          <option key={role} value={role}>{role}</option>
                        ))}
                      </select>
                    ) : (
                      <span className="workspace-role">{member.role}</span>
                    )}
                  </td>
                  <td className="small text-secondary">{new Date(member.joinedAt).toLocaleDateString()}</td>
                  <td className="text-end">
                    {editable ? (
                      <button
                        type="button"
                        className="btn btn-sm btn-outline-danger d-inline-flex align-items-center gap-1"
                        disabled={remove.isPending}
                        onClick={() => {
                          if (window.confirm(`Remove ${member.email} from ${workspace.name}?`)) {
                            remove.mutate(member.userId)
                          }
                        }}
                      >
                        <Trash2 size={14} aria-hidden="true" /> Remove
                      </button>
                    ) : null}
                  </td>
                </tr>
              )
            })}
          </tbody>
        </table>
      </div>
    </section>
  )
}
