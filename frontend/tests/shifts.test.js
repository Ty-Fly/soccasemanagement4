import { strict as assert } from 'node:assert'
import { test } from 'node:test'
import { currentShift, previousShift } from '../src/lib/shifts.js'

const local = (day, hour, minute = 0) => new Date(2026, 11, day, hour, minute)

for (const [at, name, start, end] of [
  [local(10, 7), 'Dagdienst', local(10, 7), local(10, 15)],
  [local(10, 15), 'Avonddienst', local(10, 15), local(10, 23)],
  [local(10, 23), 'Nachtdienst', local(10, 23), local(11, 7)],
  [local(11, 6, 59), 'Nachtdienst', local(10, 23), local(11, 7)],
]) {
  test(`Current shift at ${at.getHours()}:${at.getMinutes()} is ${name}`, () => {
    assert.deepEqual(currentShift(at), {
      name,
      startsAt: start.toISOString(),
      endsAt: end.toISOString(),
    })
  })
}

test('The previous shift at 07:00 started at 23:00 the previous day', () => {
  assert.deepEqual(previousShift(local(11, 7)), {
    name: 'Nachtdienst',
    startsAt: local(10, 23).toISOString(),
    endsAt: local(11, 7).toISOString(),
  })
})
