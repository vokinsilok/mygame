--- Mac65
+++ S4-rebased65
@@ -105,4 +105,5 @@
                     throw new InvalidOperationException("Вместимость задаётся с точностью до одного грамма: "+definition.Name);
             }
+            S4LiveConfiguration.Validate(administration);
             // Group completion and dissolution load all participants in one durable world transaction.
             decimal maxLevel=Read(administration,"group.maximum.level");
