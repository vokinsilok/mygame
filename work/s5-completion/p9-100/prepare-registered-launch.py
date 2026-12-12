from pathlib import Path
import hashlib,json
R=Path('/Users/vokinsilok/DevGame');D=R/'work/s5-completion/p9-100';src=R/'work/s5-completion/gameplay-probe100.py';old=src.read_text();s=old.replace('import stat\n','import stat\nimport subprocess\n')
s=s.replace("        self.metrics = {'pongs': 0, 'lease_cleanup_confirmed': False, 'native_exit_code': None}","        self.metrics = {'pongs': 0, 'lease_cleanup_confirmed': False, 'native_exit_code': None}\n        self.registered_mac = False\n        self.mac_scan_after = 0")
needle='        self.proc = await asyncio.create_subprocess_exec(*command, stdin=asyncio.subprocess.PIPE,'
i=s.index(needle);s=s[:i]+'''        game_command = command[:]
        self.registered_mac = sys.platform == 'darwin' and not self.args.headless and not getattr(self.args, 'batch_rendered', False)
        if self.registered_mac:
            app = self.args.client.parents[2]
            if app.suffix != '.app':
                raise ValueError('REGISTERED_APP_PATH_REQUIRED')
            command = ['/usr/bin/open', '-W', '-n', '-a', str(app), '--stdin', '/dev/stdin', '--stdout', '/dev/stdout', '--stderr', '/dev/null']
            # Only the existing nonsensitive local QA identity/configuration. Credentials/ticket/nonce stay in private stdio.
            for key, value in env.items():
                if key.startswith('DEVGAME_'):
                    command += ['--env', key + '=' + value]
            command += ['--args'] + game_command[1:]
'''+s[i:]
s=s.replace("self.metrics['native_launch'] = {'pid': self.proc.pid, 'argv': command,","self.metrics['native_launch'] = {'pid': self.proc.pid, 'argv': game_command,")
s=s.replace("'scope': 'actual subprocess arguments; no environment, credentials or nonce'}","'scope': 'game arguments; macOS registered launch uses open wait wrapper; credentials and nonce only private stdio',\n            'launch_method': 'macOS registered app with private stdio' if self.registered_mac else 'direct executable',\n            'wrapper_pid': self.proc.pid if self.registered_mac else None,\n            'qa_environment_names': sorted(k for k in env if k.startswith('DEVGAME_'))}")
i=s.index('    async def tick(self):');s=s[:i]+'''    def owned_registered_game_pids(self):
        if not self.registered_mac:
            return []
        rows = subprocess.run(['ps', '-axo', 'pid=,command='], capture_output=True, text=True, timeout=5, check=True).stdout.splitlines()
        found = []
        for row in rows:
            fields = row.strip().split(None, 1)
            if len(fields) != 2:
                continue
            pid, command = fields
            if command.startswith(str(self.args.client) + ' ') and '--s3-gameplay-probe' in command and str(self.directory / 'control.json') in command:
                found.append(int(pid))
        if len(found) > 1:
            raise ValueError('DUPLICATE_OWNED_REGISTERED_GAME')
        return found

'''+s[i:]
s=s.replace('    async def tick(self):\n        if self.error:', '''    async def tick(self):
        if self.registered_mac and 'registered_game_pid' not in self.metrics and time.monotonic() >= self.mac_scan_after:
            self.mac_scan_after = time.monotonic() + 1
            found = self.owned_registered_game_pids()
            if found:
                self.metrics['registered_game_pid'] = found[0]
        if self.error:''')
s=s.replace("        self.metrics['native_exit_code'] = None if self.proc is None else self.proc.returncode",'''        if self.registered_mac:
            self.metrics['launch_wrapper_exit_code'] = None if self.proc is None else self.proc.returncode
            remaining = self.owned_registered_game_pids()
            self.metrics['registered_game_forced_stop'] = bool(remaining)
            for pid in remaining:
                os.kill(pid, process_signal.SIGTERM)
            until = time.monotonic() + 5
            while remaining and time.monotonic() < until:
                await asyncio.sleep(.2)
                remaining = self.owned_registered_game_pids()
            self.metrics['registered_game_process_gone'] = not remaining
            if remaining:
                raise ValueError('REGISTERED_GAME_STOP_UNCONFIRMED')
            self.metrics['native_exit_code'] = None  # open -W does not prove the application's exit status.
        else:
            self.metrics['native_exit_code'] = None if self.proc is None else self.proc.returncode''')
p=R/'work/s5-completion/gameplay-probe100-registered.py';assert not p.exists();p.write_text(s);(D/'REGISTERED-LAUNCH-PROPOSAL.json').write_text(json.dumps({'status':'PREPARED_NOT_EXECUTED','beforeSha256':hashlib.sha256(old.encode()).hexdigest(),'afterSha256':hashlib.sha256(s.encode()).hexdigest(),'scope':'Only external QA launch/cleanup; same exact signed client, private stdio nonce bootstrap, owner/session/run/protocol/loopback checks and commands unchanged. No product or saved-world writes.','nativeExitStatusNotInferredFromOpenWrapper':True,'why':'Avoid Sky auto-opening an unbootstrapped extra app when the direct subprocess is not registered as a GUI application.'},indent=2)+'\n')
