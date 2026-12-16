import type { ReferenceSummary, ScenePlaceholderSummary } from './types'

/**
 * Casting a 3D stand-in, with the Sketch blocker's vocabulary. A person is a
 * unique person (the default), an exact character, or anonymous, and may wear
 * an appearance or role authority. A card is a background plate the finished
 * frame keeps (the default) or a stand-in it replaces.
 *
 * These helpers keep only what the service stores: the defaults are left out,
 * and a character belongs only to an exact-character figure. What the
 * inspector shows is then exactly what a save and reopen bring back.
 */
export const IDENTITY_MODES = ['Unique person', 'Exact character', 'Anonymous'] as const
export type IdentityMode = (typeof IDENTITY_MODES)[number]

export type CardRole = 'Plate' | 'Replace'

/** The authorities a figure can be cast as: characters only. */
export function castCharacters(references: readonly ReferenceSummary[]) {
  return references.filter(reference => reference.category === 'Character')
}

/** The authorities a figure can wear, as the Sketch blocker offers them. */
export function castAppearances(references: readonly ReferenceSummary[]) {
  return references.filter(reference => reference.category === 'Wardrobe' || reference.category === 'Role' || reference.category === 'Character')
}

export function identityOf(placeholder: ScenePlaceholderSummary): IdentityMode {
  return IDENTITY_MODES.find(mode => mode === placeholder.identityMode) ?? 'Unique person'
}

/** A person with one part of its cast changed, holding only what the service keeps. */
export function castPerson(
  placeholder: ScenePlaceholderSummary,
  change: { identityMode?: IdentityMode; characterReferenceId?: string | null; wardrobeReferenceId?: string | null },
): ScenePlaceholderSummary {
  if (placeholder.shape !== 'Person') return placeholder
  const mode = change.identityMode ?? identityOf(placeholder)
  const character = 'characterReferenceId' in change ? change.characterReferenceId : placeholder.characterReferenceId
  const wardrobe = 'wardrobeReferenceId' in change ? change.wardrobeReferenceId : placeholder.wardrobeReferenceId
  const rest = { ...placeholder }
  delete rest.identityMode
  delete rest.characterReferenceId
  delete rest.wardrobeReferenceId
  return {
    ...rest,
    ...(mode === 'Unique person' ? {} : { identityMode: mode }),
    ...(mode === 'Exact character' && character ? { characterReferenceId: character } : {}),
    ...(wardrobe ? { wardrobeReferenceId: wardrobe } : {}),
  }
}

export function cardRoleOf(placeholder: ScenePlaceholderSummary): CardRole {
  return placeholder.cardRole === 'Replace' ? 'Replace' : 'Plate'
}

/** A card kept as a plate or replaced in the finished frame. */
export function setCardRole(placeholder: ScenePlaceholderSummary, role: CardRole): ScenePlaceholderSummary {
  if (placeholder.shape !== 'Card') return placeholder
  const rest = { ...placeholder }
  delete rest.cardRole
  return role === 'Replace' ? { ...rest, cardRole: 'Replace' } : rest
}

/** An exact character still waiting for its character: the service refuses to save it. */
export function castIsIncomplete(placeholder: ScenePlaceholderSummary | null | undefined) {
  return placeholder?.shape === 'Person' && placeholder.identityMode === 'Exact character' && !placeholder.characterReferenceId
}

/**
 * Who a stand-in is cast as, in a few words for the object list and the
 * placement note, or nothing for an uncast person and a default card. An id
 * this project does not hold is said so rather than shown as a bare id.
 */
export function describeCast(placeholder: ScenePlaceholderSummary | null | undefined, references: readonly ReferenceSummary[]): string | undefined {
  if (!placeholder) return undefined
  if (placeholder.shape === 'Card') return cardRoleOf(placeholder) === 'Replace' ? 'replaced in the finished frame' : undefined
  if (placeholder.shape !== 'Person') return undefined
  const name = (id: string | null | undefined, missing: string) => id ? references.find(reference => reference.id === id)?.name ?? missing : undefined
  const mode = identityOf(placeholder)
  const who = mode === 'Exact character'
    ? name(placeholder.characterReferenceId, 'a character not in this project') ?? 'character not chosen'
    : mode === 'Anonymous' ? 'anonymous' : undefined
  const wearing = name(placeholder.wardrobeReferenceId, 'an appearance not in this project')
  if (!who && !wearing) return undefined
  return [who, wearing && `wearing ${wearing}`].filter(Boolean).join(', ')
}
