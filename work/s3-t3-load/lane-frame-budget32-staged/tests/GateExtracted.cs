using System;using System.Collections.Generic;using System.Threading;using System.Threading.Tasks;
public partial class GateExperiment {
        // Только main thread меняет очередь/владение. Отмена ticket потокобезопасно завершает лишь его Task.
        sealed class S3MainThreadLane
        {
            sealed class Ticket
            {
                public readonly TaskCompletionSource<bool> Completion=new TaskCompletionSource<bool>();
                public CancellationTokenRegistration Cancellation;
            }
            readonly Queue<Ticket> pending=new Queue<Ticket>();
            readonly Func<int> frame;
            readonly Func<long> clock;
            readonly long frameBudgetTicks;
            int mainThread,budgetFrame,yieldFrame;
            long spentTicks;
            bool held,pumping,reserved,yieldRequested,closed;

            public S3MainThreadLane(Func<int> frame,Func<long> clock,long frequency)
            {
                this.frame=frame??throw new ArgumentNullException(nameof(frame));
                this.clock=clock??throw new ArgumentNullException(nameof(clock));
                if(frequency<=0)throw new ArgumentOutOfRangeException(nameof(frequency));
                frameBudgetTicks=Math.Max(1,frequency/125*4); // 32 ms queued work на кадр; один owner может превысить бюджет.
            }
            void Main()
            {
                int current=Thread.CurrentThread.ManagedThreadId;
                if(mainThread==0)mainThread=current;
                else if(mainThread!=current)throw new InvalidOperationException("S3_LANE_MAIN_THREAD_REQUIRED");
            }
            int RefreshBudget()
            {
                int current=frame();
                if(current!=budgetFrame){budgetFrame=current;spentTicks=0;}
                return current;
            }
            public Task WaitAsync(CancellationToken token)
            {
                if(SynchronizationContext.Current==null)throw new InvalidOperationException("S3_LANE_MAIN_CONTEXT_REQUIRED");
                Main();
                if(closed)return Task.FromCanceled(new CancellationToken(true));
                if(token.IsCancellationRequested)return Task.FromCanceled(token);
                if(!held&&!pumping&&!reserved&&pending.Count==0){held=true;return Task.CompletedTask;}
                var ticket=new Ticket();pending.Enqueue(ticket);
                if(token.CanBeCanceled)ticket.Cancellation=token.Register(()=>ticket.Completion.TrySetCanceled(token));
                return ticket.Completion.Task;
            }
            // Events публикуют Session в вызывающем await-коде. Их обычный Release всегда оставляет fence.
            public void Release()=>ReleaseCore(false);
            // Только Request/Calendar: подтверждённые Session/Realm и cleanup уже опубликованы до вызова.
            public void ReleaseInline()=>ReleaseCore(true);
            void ReleaseCore(bool inline)
            {
                Main();
                if(!held)throw new InvalidOperationException("S3_LANE_RELEASE_WITHOUT_OWNER");
                held=false;reserved=true;
                if(closed){reserved=false;return;}
                if(!inline){yieldRequested=true;yieldFrame=frame();}
                if(pumping||!inline)return;
                Drain();
            }
            // LateUpdate идёт после Unity delayed tasks; same-frame calls не снимают publication/budget fence.
            public void Tick()
            {
                if(closed)return;
                Main();RefreshBudget();
                if(held||pumping||!reserved&&pending.Count==0)return;
                Drain();
            }
            void Drain()
            {
                if(pumping)return;
                pumping=true;reserved=true;
                try
                {
                    while(true)
                    {
                        int current=RefreshBudget();
                        if(closed){reserved=false;return;}
                        if(held){reserved=false;return;}
                        if(yieldRequested)
                        {
                            if(current==yieldFrame)return;
                            yieldRequested=false;
                        }
                        if(spentTicks>=frameBudgetTicks){yieldRequested=true;yieldFrame=current;return;}
                        while(pending.Count>0&&pending.Peek().Completion.Task.IsCanceled)
                        {var canceled=pending.Dequeue();canceled.Cancellation.Dispose();}
                        if(pending.Count==0){reserved=false;return;}
                        var ticket=pending.Dequeue();held=true;reserved=false;
                        long began=clock();
                        try
                        {
                            // Cancel до этой линейризации побеждает grant; cancel после неё не отзывает owner.
                            if(!ticket.Completion.TrySetResult(true)){held=false;reserved=true;}
                        }
                        finally
                        {
                            long elapsed=clock()-began;
                            if(elapsed>0)spentTicks=elapsed>=frameBudgetTicks-spentTicks?frameBudgetTicks:spentTicks+elapsed;
                            ticket.Cancellation.Dispose();
                        }
                        // Синхронный следующий owner вызывает Release внутри TrySetResult. Trampoline не растит stack.
                    }
                }
                finally{pumping=false;}
            }
            public void Close()
            {
                Main();
                if(closed)return;
                closed=true;reserved=false;yieldRequested=false;
                while(pending.Count>0)
                {var ticket=pending.Dequeue();ticket.Completion.TrySetCanceled(new CancellationToken(true));ticket.Cancellation.Dispose();}
                // Уже выданный owner освобождает свой permit в обычном finally.
            }
        }
}
