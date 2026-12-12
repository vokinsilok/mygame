from pathlib import Path
D=Path(__file__).parent;R=Path('/Users/vokinsilok/DevGame');I=D.parent/'integration82/proposed';base='apps/unity/DevGame/Assets/DevGame/S1/Server/'
for name in ['S1Dedicated.cs','S2PersistenceServer.cs']:
 p=base+name;src=(I/p).read_text()
 for kind in ['before','proposed']:
  out=D/kind/p;out.parent.mkdir(parents=True,exist_ok=True);assert not out.exists();out.write_text(src)
p=D/'proposed'/base/'S1Dedicated.cs';s=p.read_text();needle='            public long NlrWarningStartedUnixSeconds;';assert s.count(needle)==1;s=s.replace(needle,'            public S5NlrWarning NlrDurableWarning;\n            public long NlrDurableVersion;\n            public bool NlrWarningLoaded;\n'+needle)
needle='                await WaitS4DurableFrameAdmission();';assert s.count(needle)==1;s=s.replace(needle,'                await RestoreNlrWarning(session,false);\n'+needle)
needle='                if (s.Closing || s.Authority == null) continue;';assert s.count(needle)==1;s=s.replace(needle,'                // A disconnected body remains subject to its persisted ten-second deadline.\n                if (s.Detached && s.Closing && !S4WorldCaptureRequested && !s.Busy && !HasQueuedCombat(s) && s.Player!=null && now>=s.NextNlrCheck)\n                { s.NextNlrCheck=now+.2; CheckNlr(s,now); if(s.Busy)continue; }\n'+needle);p.write_text(s)
p=D/'proposed'/base/'S2PersistenceServer.cs';s=p.read_text();start=s.index('        void CheckNlr(Session s,double now)');end=s.index('        async Task BanNlr(Session s)',start);s=s[:start]+'''        void CheckNlr(Session s,double now) => CheckDurableNlr(s);
'''+s[end:];s=s.replace('async Task BanNlr(Session s)','async Task BanNlr(Session s,bool restoredOffline=false)',1)
a='''                if(!Guid.TryParse(accountText,out var account)||account==Guid.Empty||account!=s.Character||
                    ticketServer!=serverId||!Guid.TryParse(ticketServer,out var ticketWorld)||ticketWorld!=worldId)
                    throw new InvalidDataException("S5_NLR_SANCTION_ADMISSION_BINDING");'''
b='''                Guid account=s.Character;
                bool trustedColdRestore=restoredOffline&&!game.Network.IsListening&&!s3Ready&&s.Player==null&&
                    s.State!=null&&s.State.CharacterId==s.Character&&!sessions.Values.Contains(s);
                if(!trustedColdRestore&&(!Guid.TryParse(accountText,out account)||account==Guid.Empty||account!=s.Character||
                    ticketServer!=serverId||!Guid.TryParse(ticketServer,out var ticketWorld)||ticketWorld!=worldId))
                    throw new InvalidDataException("S5_NLR_SANCTION_ADMISSION_BINDING");
                var warning=s.NlrDurableWarning;
                if(warning==null||warning.World!=worldId||warning.Character!=s.Character||warning.Body!=s.State.BodyId||
                    DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()<warning.DeadlineUnixMilliseconds){close=false;return;}
                warning.Validate();'''
assert a in s;s=s.replace(a,b)
needle='''                    ["warning_started_unix"]=s.NlrWarningStartedUnixSeconds,''';assert needle in s;s=s.replace(needle,'''                    ["warning_operation_id"]=warning.Operation.ToString("D"),
                    ["warning_started_unix_ms"]=warning.StartedUnixMilliseconds,
                    ["warning_deadline_unix_ms"]=warning.DeadlineUnixMilliseconds,
'''+needle)
a='additionalEntities:new[]{ban},resultReceipt:audit';assert a in s;s=s.replace(a,'additionalEntities:new[]{ban,NlrWarningWrite(s,warning,true)},resultReceipt:audit')
a='''            }catch(Exception){Debug.LogError("S2_NLR_PERSIST_FAILED");}finally''';assert a in s;s=s.replace(a,'''            }catch(Exception){Debug.LogError("S2_NLR_PERSIST_FAILED");if(restoredOffline)throw;}finally''')
a='''var temporary=new Session{Character=record.CharacterId,State=state,Version=record.Snapshot.Version};await PrepareCharacter(temporary,false);state=temporary.State;RememberS3Identity(state);''';assert a in s;s=s.replace(a,'''var temporary=new Session{Character=record.CharacterId,State=state,Version=record.Snapshot.Version};await PrepareCharacter(temporary,false);await RestoreNlrWarning(temporary,true);state=temporary.State;RememberS3Identity(state);''')
p.write_text(s)
print('staged server hook edits against integration82; active source untouched')
