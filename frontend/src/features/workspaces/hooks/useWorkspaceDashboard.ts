import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import { useEffect, useState } from 'react'
import {
  acceptInvitation,
  createWorkspace,
  getWorkspace,
  listPendingInvitations,
  listWorkspaces,
  rejectInvitation,
  transferWorkspaceOwnership,
  updateWorkspace,
} from '../services/workspaces'

export function useWorkspaceDashboard(token: string | null) {
  const queryClient = useQueryClient()
  const [selectedWorkspaceId, setSelectedWorkspaceId] = useState<string | null>(() =>
    typeof window === 'undefined' ? null : window.localStorage.getItem('toolmesh-active-workspace'),
  )
  const workspaces = useQuery({
    queryKey: ['workspaces', token],
    queryFn: () => listWorkspaces(token ?? ''),
    enabled: Boolean(token),
  })
  const invitations = useQuery({
    queryKey: ['invitations', token],
    queryFn: () => listPendingInvitations(token ?? ''),
    enabled: Boolean(token),
  })
  const activeWorkspaceId = workspaces.data?.some((item) => item.id === selectedWorkspaceId)
    ? selectedWorkspaceId
    : workspaces.data?.[0]?.id ?? null
  const workspaceDetail = useQuery({
    queryKey: ['workspace', token, activeWorkspaceId],
    queryFn: () => getWorkspace(token ?? '', activeWorkspaceId ?? ''),
    enabled: Boolean(token && activeWorkspaceId),
  })

  useEffect(() => {
    if (activeWorkspaceId && activeWorkspaceId !== selectedWorkspaceId) {
      setSelectedWorkspaceId(activeWorkspaceId)
    }
    if (activeWorkspaceId) {
      window.localStorage.setItem('toolmesh-active-workspace', activeWorkspaceId)
    }
  }, [activeWorkspaceId, selectedWorkspaceId])

  const createWorkspaceMutation = useMutation({
    mutationFn: ({ name, description }: { name: string; description?: string }) =>
      createWorkspace(token ?? '', { name, description }),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['workspaces', token] })
    },
  })

  const respondToInvitationMutation = useMutation({
    mutationFn: ({ invitationId, action }: { invitationId: string; action: 'accept' | 'reject' }) =>
      action === 'accept' ? acceptInvitation(token ?? '', invitationId) : rejectInvitation(token ?? '', invitationId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['invitations', token] })
      await queryClient.invalidateQueries({ queryKey: ['workspaces', token] })
    },
  })

  const updateWorkspaceMutation = useMutation({
    mutationFn: (input: { name: string; description?: string }) =>
      updateWorkspace(token ?? '', activeWorkspaceId ?? '', input),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['workspaces', token] })
      await queryClient.invalidateQueries({ queryKey: ['workspace', token, activeWorkspaceId] })
    },
  })

  const transferOwnershipMutation = useMutation({
    mutationFn: (newOwnerUserId: string) =>
      transferWorkspaceOwnership(token ?? '', activeWorkspaceId ?? '', newOwnerUserId),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['workspaces', token] })
      await queryClient.invalidateQueries({ queryKey: ['workspace', token, activeWorkspaceId] })
    },
  })

  return {
    createWorkspace: (values: { name: string; description?: string }) =>
      createWorkspaceMutation.mutate(values),
    activeWorkspaceId,
    invitations: invitations.data,
    isLoading: workspaces.isLoading,
    selectWorkspace: (workspaceId: string) => {
      setSelectedWorkspaceId(workspaceId)
      window.localStorage.setItem('toolmesh-active-workspace', workspaceId)
    },
    updateWorkspace: (values: { name: string; description?: string }) =>
      updateWorkspaceMutation.mutate(values),
    transferOwnership: (newOwnerUserId: string) => transferOwnershipMutation.mutate(newOwnerUserId),
    workspaceDetail: workspaceDetail.data,
    workspaceError:
      updateWorkspaceMutation.error ??
      transferOwnershipMutation.error ??
      createWorkspaceMutation.error ??
      respondToInvitationMutation.error,
    respondToInvitation: (invitationId: string, action: 'accept' | 'reject') =>
      respondToInvitationMutation.mutate({ invitationId, action }),
    workspaces: workspaces.data,
  }
}
