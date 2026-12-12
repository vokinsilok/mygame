"""Только adapter boot пациента49; не CLI и не законченный rescue driver."""
import asyncio
import time
import uuid


def target49_actor(e, checkpoint):
    """Root caller pins checkpoint/helper/client/runtime before importing this adapter."""
    class Target49(e.Actor):
        async def boot(self, reconnect=False):
            before = checkpoint['result']['snapshot']
            e.require(self.ordinal == 49 and self.route.args.run == 't3-r1' and not reconnect
                      and checkpoint['action'] == 'inspect' and checkpoint['result']['readonly_inspection'] is True
                      and checkpoint['run_id'] == self.route.values['run_id']
                      and checkpoint['server_id'] == self.route.values['server']
                      and before['character_id'] == self.row['account_id'] and before['life'] == 'Unconscious',
                      'ONLY_SEALED_ORDINARY_PATIENT49_UNCONSCIOUS')
            self.owner = before['public_id']
            self.directory = e.native.isolated.run_path('t3-r1')/'private'/('native-'+uuid.uuid4().hex)
            self.directory.mkdir(mode=0o700)
            self.sequence = 0
            self.idle_ready = False
            self.client = e.GuardedNative(self.route.args, self.route.values, self.directory,
                                         self.credential, self.row['account_id'])
            e.native.write_private(self.directory/'control.json', self.envelope(0, {'kind': 'snapshot'}, 30, owner=''))
            self.active = True
            await asyncio.wait_for(self.client.start(), min(25, self.route.remaining()))
            sample = await self.command({'kind': 'snapshot'}, 'patient49-boot', sequence=0, existing=True)
            e.require(sample.get('owner_public_id') == self.owner, 'PATIENT49_EXACT_PUBLIC_OWNER')
            arrival = await self.command({'kind': 'arrival', 'choice': 0}, 'patient49-continue')
            e.require(arrival.get('status') == 'arrival_complete' and arrival.get('arrival_selection_allowed') is False,
                      'PATIENT49_NORMAL_CONTINUE_NO_NEW_BODY_CHOICE')
            until = time.monotonic()+min(20, self.route.remaining())
            while True:
                e.require(time.monotonic() <= until, 'PATIENT49_BOOT_DEADLINE')
                sample = await self.command({'kind': 'snapshot'}, 'patient49-ready-'+str(self.sequence+1))
                e.require(time.monotonic() <= until, 'PATIENT49_BOOT_DEADLINE_AFTER_AWAIT')
                if sample.get('avatar_ready') is True and sample.get('life') == 1:
                    medical = sample.get('medical', {})
                    if len(medical.get('body_health', [])) == len(medical.get('body_bleeding', [])) == 7:
                        break
                await asyncio.sleep(.1)
            e.require(sample.get('owner_public_id') == self.owner and sample.get('blood', 0) >= 3000
                      and isinstance(sample.get('owner_client_id'), int) and sample['owner_client_id'] >= 0,
                      'PATIENT49_FRESH_OWNER_MEDICAL_NOT_CONSCIOUS_GUARD')
            closed = await self.command({'kind': 'menu', 'menu': 'close'}, 'patient49-close-menu')
            e.require(closed.get('status') == 'presentation_hook_invoked', 'PATIENT49_MENU_CLOSED')
            await self.refresh('patient49-initial')
            e.require(e.money(self.view) == before['money']
                      and e.ids(self.view) == {row['uid'] for row in before['items']}, 'PATIENT49_MONEY_AND_FULL_UID_SET')
            p, old = sample['current_position'], before['position']
            e.require(sum((p[k]-old[k])**2 for k in ('x', 'y', 'z')) <= .5**2, 'PATIENT49_SAVED_POSE_NO_UNREVIEWED_FALLBACK')
            self.idle_ready = True
    return Target49
