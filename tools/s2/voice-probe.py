#!/usr/bin/env python3
"""Native COM-001: два прежних изолированных QA аккаунта, генерированный PCM, без микрофона."""
import argparse
import asyncio
import importlib.util
import json
import math
import os
from pathlib import Path
import re
import secrets
import signal
import time
import urllib.parse

spec = importlib.util.spec_from_file_location('s2_fault_comms', Path(__file__).with_name('fault-comms.py'))
fault = importlib.util.module_from_spec(spec)
spec.loader.exec_module(fault)
load = fault.load
PROFILE = 's2.0.2-dev'


class VoiceClient(fault.ProbeClient):
    def __init__(self, args, index, private, role):
        super().__init__(args, index, private)
        self.role = role
        self.control = private / ('voice-control-' + secrets.token_hex(8) + '.json')
        self.control_sequence = 0
        self.self_id = self.peer_id = ''
        self.binding_sequence = None
        self.health_baseline = None
        self.microphone_enabled_seen = False
        self.generated_frames_seen = 0

    def control_phase(self, phase, transmit=False):
        self.control_sequence += 1
        fault.write_private(self.control, {'sequence': self.control_sequence, 'phase': phase, 'transmit': transmit, 'self_public_id': self.self_id, 'peer_public_id': self.peer_id})

    async def start(self):
        record = load.read_credentials(self.private, self.index)
        self.token = (await self.http('login', {'login': record['login'], 'password': record['password']}))['access_token']
        self.control_phase('observe')
        env = {k: v for k, v in os.environ.items() if not (k.startswith('DEVGAME_') and any(x in k for x in ('KEY', 'DB', 'DATABASE', 'TOKEN')))}
        env['DEVGAME_SYNTHETIC_TEST'] = '1'
        command = [self.args.client, '--s1-client', '--s2-voice-probe', '--s2-voice-control', str(self.control), '--s2-voice-role', self.role, '-logFile', '-']
        if self.args.window:
            command.append('--s2-voice-window')
        else:
            command.extend(['-batchmode', '-nographics'])
        if self.args.devices_only:
            command.append('--s2-voice-list-devices')
        if self.args.real_microphone and self.role == 'sender':
            command.extend(['--s2-real-microphone', '--s2-microphone-device-index', str(self.args.microphone_device_index)])
        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE, stdout=asyncio.subprocess.PIPE, stderr=asyncio.subprocess.DEVNULL, env=env, cwd=str(Path(self.args.client).parent), limit=1024 * 1024)
        await self.send(kind='bootstrap', common_url=self.args.common)
        self.reader = asyncio.create_task(self.read())

    async def read(self):
        while line := await self.proc.stdout.readline():
            if len(line) > 16384:
                continue
            text = line.decode(errors='replace').strip()
            try:
                if 'S2VOICE ' in text:
                    sample = json.loads(text.split('S2VOICE ', 1)[1])
                    if not isinstance(sample, dict) or any(isinstance(v, float) and not math.isfinite(v) for v in sample.values()):
                        raise ValueError('VOICE_SAMPLE')
                    self.latest, self.sample_time = sample, time.monotonic()
                    self.microphone_enabled_seen |= sample.get('microphone_enabled') is True
                    self.generated_frames_seen = max(self.generated_frames_seen, sample.get('frames_sent', 0))
                    self.metrics['samples'] += 1
                    if sample.get('connected') is True:
                        self.connected_once = True
                    elif self.connected_once and self.disconnected_at is None:
                        self.disconnected_at = time.monotonic()
                    continue
                if not text.startswith('{'):
                    if any(code in text for code in ('Exception:', 'S1_BOOTSTRAP_FAILED', 'S2_SIMULATION_FAILED')):
                        self.metrics['errors'] += 1
                    continue
                packet = json.loads(text)
                if packet.get('nonce') != self.nonce:
                    continue
                kind = packet.get('kind')
                if kind == 'ping':
                    await self.send(kind='pong')
                elif kind == 'pong':
                    self.metrics['pongs'] += 1
                    self.last_pong = time.monotonic()
                elif kind == 'catalog':
                    await self.send(kind='catalog', servers=(await self.http('catalog'))['servers'])
                elif kind == 'select' and not self.stopping:
                    server = next(s for s in (await self.http('catalog'))['servers'] if s['server_id'] == packet['server_id'])
                    if server['profile_version'] != PROFILE or server['protocol_version'] != 's1-v1' or server['host'] not in ('localhost', '127.0.0.1', '::1') or self.lease:
                        raise ValueError('PROFILE_OR_WORLD')
                    self.lease = await self.http('sessions/issue', {'server_id': server['server_id']})
                    await self.send(kind='admission', **{k: self.lease[k] for k in ('account_id', 'server_id', 'session_id', 'generation', 'expires_at', 'ticket')}, **{k: server[k] for k in ('host', 'port', 'profile_version')})
            except asyncio.CancelledError:
                raise
            except Exception:
                self.metrics['errors'] += 1
                if not self.stopping:
                    try:
                        await self.send(kind='error', error='HARNESS_REQUEST_FAILED')
                    except (BrokenPipeError, ConnectionResetError):
                        pass


class Run(fault.Run):
    def __init__(self, args):
        super().__init__(args)
        self.stages = []

    def guard_clients(self):
        super().guard_clients()
        for client in self.clients:
            if client.stopping:
                continue
            sample = client.latest
            if not self.args.real_microphone or client.role != 'sender':
                self.check(not client.microphone_enabled_seen, 'microphone_enabled_without_real_mode')
            elif sample.get('ready') is True:
                self.check(sample.get('real_microphone_authorized') is True, 'real_microphone_consent_gate')
            self.check(sample.get('isolation_failed') is not True, 'unexpected_peer_or_identity')
            if sample.get('ready') is True:
                self.check(sample.get('life') == 0 and sample.get('bleeding') == 0, 'unexpected_injury_or_life')
                if client.health_baseline is not None:
                    self.check(sample.get('health_total', -1) >= client.health_baseline - .01, 'unexpected_health_loss')
                if client.binding_sequence is not None and sample.get('sequence', 0) >= client.binding_sequence:
                    self.check(sample.get('isolated') is True, 'exact_peer_lost')

    async def client(self, index, role):
        client = VoiceClient(self.args, index, self.private, role)
        self.clients.append(client)
        await client.start()
        await self.wait(lambda: client.latest.get('ready') is True and client.latest.get('connected') is True, 45, 'native_admission')
        self.check(re.fullmatch(r'DG-[0-9a-f]{32}', client.latest.get('owner_public_id', '')), 'owner_identity')
        client.health_baseline = client.latest['health_total']
        self.check(client.health_baseline >= 499.9, 'requires_healthy_qa_character')
        if not self.args.real_microphone and not self.args.devices_only:
            if self.args.existing_radios:
                self.check(client.latest.get('radios') == 1 and client.latest.get('battery_seconds',0)>0, 'requires_existing_charged_radio')
            else:
                self.check(client.latest.get('radios') == 0 and client.latest.get('money', 0) >= 120, 'requires_fresh_qa_character')
        return client

    def bind_pair(self, sender, receiver):
        self.check(sender.latest['owner_public_id'] != receiver.latest['owner_public_id'], 'distinct_accounts_required')
        for client, other in ((sender, receiver), (receiver, sender)):
            client.self_id, client.peer_id = client.latest['owner_public_id'], other.latest['owner_public_id']
            client.binding_sequence = client.control_sequence + 1

    async def move(self, name):
        for client in self.clients:
            client.control_phase(name)
        await self.wait(lambda: all(c.latest.get('sequence') == c.control_sequence and c.latest.get('phase') == name and c.latest.get('isolated') is True and c.latest.get('at_target') is True and c.latest.get('arrival_selection_pending') is False and c.latest.get('radio_ready') is True for c in self.clients), 90, 'navigation_or_radio_' + name)
        # Дождаться хвоста UDP предыдущего этапа до фиксации baseline.
        await self.observe(.8)

    @staticmethod
    def updates(sample):
        return sample.get('local_updates', 0) + sample.get('radio_updates', 0)

    async def stream(self, name, channel, seconds=4):
        await self.move(name)
        sender, receiver = self.clients
        baseline = dict(receiver.latest)
        battery_before = [c.latest['battery_seconds'] for c in self.clients]
        sender.control_phase(name, transmit=True)
        await self.wait(lambda: sender.latest.get('sequence') == sender.control_sequence and sender.latest.get('transmit') is True and sender.latest.get('frames_sent', 0) >= 3, 5, 'sender_not_streaming_' + name)
        if channel is None:
            await self.observe(seconds, lambda: self.updates(receiver.latest) == self.updates(baseline), 'out_of_range_or_mismatch_delivered_' + name)
        else:
            await self.wait(lambda: receiver.latest.get(channel + '_updates', 0) >= baseline.get(channel + '_updates', 0) + 3 and receiver.latest.get(channel + '_age', 999) < .5, 5, 'voice_not_received_' + name)
            await self.observe(seconds, lambda: receiver.latest.get(channel + '_age', 999) < .75 and sender.latest.get('transmit') is True and all(c.latest.get('at_target') is True for c in self.clients), 'voice_stream_interrupted_' + name)
        after = dict(receiver.latest)
        sent = sender.latest.get('frames_sent', 0)
        self.check(sent >= 60, 'insufficient_transmitted_frames_' + name)
        local_delta = after.get('local_updates', 0) - baseline.get('local_updates', 0)
        radio_delta = after.get('radio_updates', 0) - baseline.get('radio_updates', 0)
        if channel is not None:
            self.check((local_delta if channel == 'local' else radio_delta) >= 20, 'insufficient_native_delivery_' + name)
            self.check(after.get(channel + '_playing') is True and after.get(channel + '_gain', 0) > 0, 'playback_not_initialized_' + name)
            self.check((radio_delta if channel == 'local' else local_delta) == 0, 'wrong_playback_channel_' + name)
            if self.args.window:
                self.check(after.get('audio_window') is True and after.get(channel + '_rms', 0) > .001, 'window_audio_output_not_observed_' + name)
        distance = math.hypot(sender.latest['x'] - receiver.latest['x'], sender.latest['z'] - receiver.latest['z'])
        row = {'stage': name, 'distance_metres': round(distance, 3), 'frames_sent': sent, 'local_delivery_updates': local_delta, 'radio_delivery_updates': radio_delta, 'local_channel_3d_observed': local_delta > 0 and after.get('local_playing') is True, 'radio_channel_2d_observed': radio_delta > 0 and after.get('radio_playing') is True, 'local_gain': after.get('local_gain', 0), 'radio_gain': after.get('radio_gain', 0), 'local_output_rms_peak': after.get('local_rms', 0), 'radio_output_rms_peak': after.get('radio_rms', 0), 'window_output_observed': self.args.window and channel is not None, 'sender_frequency_khz': sender.latest['radio_frequency_khz'], 'receiver_frequency_khz': receiver.latest['radio_frequency_khz'], 'sender_radio_active': sender.latest['radio_active'], 'receiver_radio_active': receiver.latest['radio_active'], 'sender_battery_before_seconds': battery_before[0], 'sender_battery_after_seconds': sender.latest['battery_seconds'], 'receiver_battery_before_seconds': battery_before[1], 'receiver_battery_after_seconds': receiver.latest['battery_seconds']}
        self.stages.append(row)
        sender.control_phase(name)
        await self.wait(lambda: sender.latest.get('sequence') == sender.control_sequence and sender.latest.get('transmit') is False, 3, 'sender_stop_unobserved')
        print(json.dumps({'stage': name, 'observed': True}), flush=True)
        return row

    async def scenario(self):
        sender = await self.client(self.args.sender_index, 'sender')
        receiver = await self.client(self.args.receiver_index, 'receiver')
        self.bind_pair(sender, receiver)
        money_before = [c.latest['money'] for c in self.clients]
        if self.args.existing_radios:
            self.events['preexisting_charged_radios_no_purchase'] = True
        else:
            await self.move('purchase')
            await self.wait(lambda: all(c.latest.get('radios') == 1 and c.latest.get('battery_seconds', 0) > 0 and c.latest.get('money') == money_before[i] - 120 and c.latest.get('purchase_requests') == 1 for i, c in enumerate(self.clients)), 15, 'ordinary_radio_purchase')
            self.events['ordinary_radio_purchase_each_120'] = True
        await self.stream('open_whisper', 'local')
        direct = await self.stream('open_normal', 'local')
        self.check(2.3 <= direct['distance_metres'] <= 3.7, 'matched_distance_baseline')
        await self.stream('near_whisper', None)
        await self.stream('near_normal', 'local')
        wall = await self.stream('wall_normal', 'local')
        self.check(abs(wall['distance_metres'] - direct['distance_metres']) <= .5, 'wall_distance_not_matched')
        ratio = wall['local_gain'] / direct['local_gain']
        self.check(.09 <= ratio <= .17, 'wall_occlusion_not_minus18db')
        self.events.update(wall_gain_ratio=round(ratio, 5), wall_attenuation_db=round(20 * math.log10(ratio), 3))
        matched = await self.stream('radio_match', 'radio', 6)
        sender_loss = matched['sender_battery_before_seconds'] - matched['sender_battery_after_seconds']
        receiver_loss = matched['receiver_battery_before_seconds'] - matched['receiver_battery_after_seconds']
        self.check(sender_loss > receiver_loss + .5 and receiver_loss > 0, 'radio_charge_tx_rx_not_observed')
        self.events.update(radio_tx_charge_loss_seconds=sender_loss, radio_rx_charge_loss_seconds=receiver_loss)
        await self.stream('radio_mismatch', None)
        await self.stream('radio_restore', 'radio')
        await self.move('radio_off')
        off_before = [c.latest['battery_seconds'] for c in self.clients]
        await self.observe(3, lambda: all(c.latest.get('radio_active') is False for c in self.clients), 'radio_off_not_retained')
        self.check(all(abs(c.latest['battery_seconds'] - off_before[i]) < .01 for i, c in enumerate(self.clients)), 'inactive_radio_charge_consumed')
        self.events['inactive_radio_charge_preserved'] = True
        # Дальние точки идут последними: нет пешего возврата через высокий край terrain у z22.
        await self.stream('normal_outside', None)
        await self.stream('shout_inside', 'local')
        await self.stream('shout_outside', None)
        if self.args.existing_radios:
            self.check(all(c.latest['money']==money_before[i] and c.latest.get('radios')==1 and c.latest.get('purchase_requests')==0 for i,c in enumerate(self.clients)), 'existing_radio_or_money_changed')
            self.events['existing_radio_quantity_and_money_preserved'] = True

    async def devices(self):
        sender = await self.client(self.args.sender_index, 'sender')
        receiver = await self.client(self.args.receiver_index, 'receiver')
        self.bind_pair(sender, receiver)
        for client in self.clients:
            client.control_phase('observe')
        await self.wait(lambda: all(c.latest.get('sequence') == c.control_sequence and c.latest.get('isolated') is True and 'microphone_devices' in c.latest for c in self.clients), 10, 'device_report_not_observed')
        await self.observe(1)
        self.events['microphone_devices_count'] = min(64, max(0, int(sender.latest['microphone_devices'])))
        self.check(all(c.generated_frames_seen == 0 and not c.microphone_enabled_seen for c in self.clients), 'device_report_enabled_capture')

    async def real_microphone(self):
        # Sender создаётся последним: его обычное native окно получает фокус. Потеря фокуса останавливает capture.
        receiver = await self.client(self.args.receiver_index, 'receiver')
        sender = await self.client(self.args.sender_index, 'sender')
        self.bind_pair(sender, receiver)
        await self.move('real_prepare')
        receiver.control_phase('real_capture')
        sender.control_phase('real_capture', transmit=True)
        await self.wait(lambda: sender.latest.get('microphone_attempted') is True and sender.latest.get('microphone_enabled') is True, 8, 'consented_microphone_not_started')
        enabled_at = time.monotonic()
        await self.wait(lambda: sender.latest.get('microphone_frames', 0) >= 3 and receiver.latest.get('local_updates', 0) >= 3 and receiver.latest.get('local_age', 999) < 1, 14, 'real_microphone_voice_not_delivered')
        await self.observe(2)
        observed = dict(receiver.latest)
        capture = dict(sender.latest)
        self.check(capture.get('microphone_rms_peak', 0) > .001 and observed.get('local_rms', 0) > .001 and observed.get('local_playing') is True, 'real_microphone_output_not_observed')
        sender.control_phase('real_done')
        receiver.control_phase('real_done')
        await self.wait(lambda: sender.latest.get('sequence') == sender.control_sequence and sender.latest.get('microphone_enabled') is False and sender.latest.get('microphone_stopped') is True, 3, 'microphone_stop_not_observed')
        self.check(all(c.generated_frames_seen == 0 for c in self.clients), 'generated_pcm_in_real_mode')
        self.events.update(microphone_frames=int(capture['microphone_frames']), microphone_rms_peak=capture['microphone_rms_peak'], microphone_peak=capture['microphone_peak'], microphone_devices_count=int(capture.get('microphone_devices', 0)), native_local_delivery_updates=int(observed['local_updates']), output_rms_peak=observed['local_rms'], capture_observation_seconds=round(time.monotonic() - enabled_at, 3), microphone_disabled_before_cleanup=True)

    async def execute(self):
        failure = None
        for sig in (signal.SIGTERM, signal.SIGINT):
            asyncio.get_running_loop().add_signal_handler(sig, self.interrupted.set)
        try:
            record = load.read_credentials(self.private, self.args.sender_index)
            token = (await asyncio.to_thread(load.api, self.args.common, 'login', None, {'login': record['login'], 'password': record['password']}))['access_token']
            try:
                catalog = (await asyncio.to_thread(load.api, self.args.common, 'catalog', token))['servers']
                self.check(len(catalog) == 1 and catalog[0].get('profile_version') == PROFILE and catalog[0].get('available') is True and catalog[0].get('online') == 0, 'requires_isolated_qa_world')
            finally:
                await asyncio.to_thread(load.api, self.args.common, 'logout', token, {})
            if self.args.devices_only:
                await self.devices()
            elif self.args.real_microphone:
                await self.real_microphone()
            else:
                await self.scenario()
        except ValueError as error:
            failure = str(error) if re.fullmatch(r'[A-Za-z0-9_-]{1,100}', str(error)) else 'invalid_observation'
        except Exception:
            failure = 'harness_or_service_failure'
        finally:
            safe=('phase','sequence','ready','connected','isolated','isolation_failed','at_target','x','z','waypoint_index','waypoint_count','next_x','next_z','focused','life','health_total','radio_ready','radio_active','radio_frequency_khz','microphone_attempted','microphone_enabled','microphone_stopped','microphone_frames')
            final_projection=[{k:c.latest.get(k) for k in safe} for c in self.clients]
            cleanup = await asyncio.gather(*(c.finish() for c in self.clients), return_exceptions=True)
        if failure is None and any(isinstance(x, BaseException) for x in cleanup):
            failure = 'cleanup_failed'
        if failure is None and (len(self.clients) != 2 or any(c.proc is None or c.proc.returncode != 0 or c.metrics.get('lease_cleanup_confirmed') is not True or c.metrics['errors'] for c in self.clients)):
            failure = 'native_or_cleanup_not_successful'
        if failure is None and self.interrupted.is_set():
            failure = 'interrupted'
        microphone_enabled = any(c.microphone_enabled_seen for c in self.clients)
        delivery_observed = any(s['local_delivery_updates'] > 0 or s['radio_delivery_updates'] > 0 for s in self.stages) or self.events.get('native_local_delivery_updates', 0) > 0
        summary = {'profile': PROFILE, 'test_only': True, 'generated_pcm': not self.args.real_microphone and not self.args.devices_only, 'real_microphone': self.args.real_microphone, 'devices_only': self.args.devices_only, 'permissionRequested': self.args.real_microphone and any(c.latest.get('microphone_attempted') is True for c in self.clients), 'microphoneEnabled': microphone_enabled, 'nativePCMdelivery': delivery_observed, 'windowed_playback': self.args.window, 'passed': failure is None, 'failure': failure, 'elapsed_seconds': round(time.monotonic() - self.started, 3), 'observed': self.events, 'stages': self.stages, 'clients': [{'samples': c.metrics['samples'], 'pongs': c.metrics['pongs'], 'errors': c.metrics['errors'], 'exit_code': c.proc.returncode if c.proc else None, 'lease_cleanup_confirmed': c.metrics.get('lease_cleanup_confirmed') is True} for c in self.clients], 'not_verified': ([] if self.args.real_microphone and failure is None else ['real_microphone_capture']) + ['physical_device_hearing', 'mixed_OS_session', 'full_T2']}
        summary['preexisting_radios'] = self.args.existing_radios
        summary['final_projection'] = final_projection
        fault.write_private(Path(self.args.summary), summary)
        print(json.dumps({'passed': summary['passed'], 'failure': failure}), flush=True)
        return 0 if summary['passed'] else 1


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--client', required=True)
    parser.add_argument('--private', required=True)
    parser.add_argument('--common', default='http://127.0.0.1:5180')
    parser.add_argument('--summary', required=True)
    parser.add_argument('--sender-index', type=int, default=0)
    parser.add_argument('--receiver-index', type=int, default=1)
    parser.add_argument('--timeout', type=int, default=600)
    parser.add_argument('--existing-radios', action='store_true', help='Generated PCM на уже купленных рациях; без повторной покупки/выдачи')
    parser.add_argument('--window', action='store_true', help='Обычные native окна; проверяет GetOutputData RMS вместо одного headless relay/gain')
    parser.add_argument('--real-microphone', action='store_true', help='Отдельный capture<=15с, только после action-time разрешения владельца')
    parser.add_argument('--s2-real-microphone', action='store_true', help='Отдельное явное разрешение native capture для consented session')
    parser.add_argument('--devices-only', action='store_true', help='Только bounded count устройств, без включения микрофона/PCM')
    parser.add_argument('--microphone-device-index', type=int, default=0)
    args = parser.parse_args()
    if args.real_microphone:
        if not args.window or not args.s2_real_microphone or os.environ.get('DEVGAME_MIC_CONSENT') != '1':
            parser.error('Реальный микрофон требует --window --s2-real-microphone, DEVGAME_MIC_CONSENT=1 и отдельного ответа владельца непосредственно перед запуском')
    elif args.s2_real_microphone:
        parser.error('--s2-real-microphone используется только вместе с --real-microphone')
    if args.existing_radios and (args.devices_only or args.real_microphone):
        parser.error('--existing-radios относится только к generated PCM')
    if args.devices_only and args.real_microphone:
        parser.error('--devices-only не включает реальный capture')
    if not 0 <= args.microphone_device_index < 64:
        parser.error('microphone-device-index0..63')
    parsed = urllib.parse.urlsplit(args.common)
    if parsed.scheme != 'http' or parsed.hostname not in ('localhost', '127.0.0.1', '::1') or parsed.port != 5180 or parsed.path or parsed.query or parsed.fragment or parsed.username:
        parser.error('Требуется изолированный loopback QA common на5180')
    if not 180 <= args.timeout <= 900 or not 0 <= args.sender_index < 10 or not 0 <= args.receiver_index < 10 or args.sender_index == args.receiver_index:
        parser.error('timeout180..900 и два разных indices0..9')
    args.marker = 'S2QA-' + secrets.token_hex(16)
    return asyncio.run(Run(args).execute())


if __name__ == '__main__':
    raise SystemExit(main())
