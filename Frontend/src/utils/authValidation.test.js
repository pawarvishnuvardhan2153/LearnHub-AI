import { describe, expect, it } from 'vitest'
import { confirmationError, emailError, registrationPasswordError } from './authValidation'

describe('registration form validation', () => {
  it('rejects malformed email and short passwords', () => {
    expect(emailError('not-an-email')).toBeTruthy()
    expect(registrationPasswordError('Short1!')).toBeTruthy()
  })
  it('requires matching confirmation before submitting', () => {
    expect(confirmationError('LongPassword1!', 'DifferentPassword1!')).toBeTruthy()
    expect(confirmationError('LongPassword1!', 'LongPassword1!')).toBe('')
  })
})
