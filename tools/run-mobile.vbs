Set sh = CreateObject("WScript.Shell")
sh.CurrentDirectory = "D:\DeepSeek-Harness\MinecraftTetris\BuildSubstrata"
sh.Run """D:\DeepSeek-Harness\MinecraftTetris\BuildSubstrata\Substrata.exe"" -mobile -window 400x890", 1, False
