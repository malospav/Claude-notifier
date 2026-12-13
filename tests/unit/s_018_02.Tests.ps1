BeforeAll {
    $repoRoot = Resolve-Path (Join-Path $PSScriptRoot '..\..')
    . (Join-Path $repoRoot 'src\ClaudeNotifier.Tray.ps1')
    Add-Type -AssemblyName System.Windows.Forms, System.Drawing
    [void](Import-NotifierUi)
    function Iso([datetime]$T) { return $T.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", [Globalization.CultureInfo]::InvariantCulture) }
}

Describe 's_018_02 · сводка дня и забытые сеансы' {
    BeforeEach {
        $script:TrayDataRoot = Join-Path $TestDrive ('d-' + [guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory $script:TrayDataRoot -Force | Out-Null
        $script:DigestDay = $null
    }

    It 'текст сводки: задачи с правильным окончанием, время, расход; пустой день — без сводки' {
        Format-NotifierDigest -Tasks 1 -Seconds 3600 -Cost 0 | Should -Be 'Сегодня: 1 задача · работа 1 ч 00 мин'
        Format-NotifierDigest -Tasks 3 -Seconds 600 -Cost 4.2 | Should -Be 'Сегодня: 3 задачи · работа 10 мин · ≈ $4,20'
        Format-NotifierDigest -Tasks 11 -Seconds 0 -Cost 0 | Should -Be 'Сегодня: 11 задач'
        Format-NotifierDigest -Tasks 0 -Seconds 30 -Cost 0 | Should -Be ''
    }

    It 'задачи за сегодня — события «Готово» в истории по местной дате' {
        $now = [datetime]::Now
        $items = @(
            [pscustomobject]@{ type = 'done'; ts = (Iso $now.ToUniversalTime()) },
            [pscustomobject]@{ type = 'done'; ts = (Iso $now.ToUniversalTime().AddMinutes(-5)) },
            [pscustomobject]@{ type = 'error'; ts = (Iso $now.ToUniversalTime()) },
            [pscustomobject]@{ type = 'done'; ts = (Iso $now.ToUniversalTime().AddDays(-2)) })
        Save-NotifierHistory -Items $items -DataRoot $script:TrayDataRoot
        Get-NotifierTodayTasks -Now $now -DataRoot $script:TrayDataRoot | Should -Be 2
    }

    It 'сводка показывается раз в день после назначенного часа, когда вы за ПК; день запоминается' {
        Mock Test-NotifierNotchActive { $true }
        Mock Start-NotifierActivityScan { $true }
        $now = [datetime]'2026-11-19T19:30'
        $script:ActivitySummary = [pscustomobject]@{ Updated = $now.AddMinutes(-1); Days = @([pscustomobject]@{ date = '2026-11-19'; seconds = 5400; cost = 2.5; tokens = 1; prompts = 1 }) }
        Invoke-NotifierDigest -Now $now.Date.AddHours(17) -IdleSeconds 0 | Should -Be $false   # раньше 18:00
        Invoke-NotifierDigest -Now $now -IdleSeconds 600 | Should -Be $false                   # вас нет
        Invoke-NotifierDigest -Now $now -IdleSeconds 0 | Should -Be $true
        Invoke-NotifierDigest -Now $now.AddMinutes(30) -IdleSeconds 0 | Should -Be $false      # уже показана
        (Get-Content -LiteralPath (Join-Path $script:TrayDataRoot 'digest.txt') -Raw).Trim() | Should -Be '2026-11-19'
        $script:DigestDay = $null
        Invoke-NotifierDigest -Now $now.AddMinutes(40) -IdleSeconds 0 | Should -Be $false      # и после перезапуска
        # Статистика устарела — сначала пересчитать.
        $script:DigestDay = ''; $script:ActivitySummary.Updated = $now.AddHours(-2)
        Invoke-NotifierDigest -Now $now.AddDays(1) -IdleSeconds 0 | Should -Be $false
        Assert-MockCalled Start-NotifierActivityScan -Times 1 -Exactly -Scope It
        [IO.File]::WriteAllText((Join-Path $script:TrayDataRoot 'config.json'), '{"notch":{"digest":false}}')
        $script:ActivitySummary.Updated = $now.AddDays(1)
        Invoke-NotifierDigest -Now $now.AddDays(1) -IdleSeconds 0 | Should -Be $false
    }

    It 'забытый сеанс: напоминание через push.remind и ещё через столько же, не больше двух; другие статусы — нет' {
        $cfg = Get-NotifierDefaultConfig
        $cfg.push.enabled = $true; $cfg.push.remind = 30
        $now = [datetime]::UtcNow
        $script:Forgotten = @{}
        $s = @(
            [pscustomobject]@{ session_id = 'w1'; state = 'waiting'; since = (Iso $now.AddMinutes(-31)); project = 'shop'; origin = 'cli'; preview = 'Закоммитить?' },
            [pscustomobject]@{ session_id = 'w2'; state = 'working'; since = (Iso $now.AddMinutes(-90)); project = 'x'; origin = 'cli' },
            [pscustomobject]@{ session_id = 'w3'; state = 'waiting'; since = (Iso $now.AddMinutes(-10)); project = 'y'; origin = 'cli'; preview = 'Продолжить?' },
            [pscustomobject]@{ session_id = 'w4'; state = 'waiting'; since = (Iso $now.AddMinutes(-90)); project = 'z'; origin = 'cli'; preview = 'Готово, тесты зелёные.' })   # ничего не спросил — не напоминаем
        $e = @(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now)
        $e.Count | Should -Be 1
        $e[0].session_id | Should -Be 'w1'
        $e[0].title | Should -Match '^Всё ещё ждёт ответа'
        @(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now.AddMinutes(5)).Count | Should -Be 0   # второе — через 60 мин
        # +30 мин: второе для w1 (ждёт 61 мин) и первое для w3 (ждёт 40 мин).
        (@(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now.AddMinutes(30)) | ForEach-Object { $_.session_id }) -join ',' | Should -Be 'w1,w3'
        (@(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now.AddMinutes(300)) | ForEach-Object { $_.session_id }) -join ',' | Should -Be 'w3'   # у w1 — уже два
        @(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now.AddMinutes(600)).Count | Should -Be 0
        $cfg.push.remind = 0
        $script:Forgotten = @{}
        @(Get-NotifierForgottenReminders -Sessions $s -Config $cfg -Now $now).Count | Should -Be 0
    }
}

Describe 's_018_02 · проверка работы и выпуски' {
    It 'шторка не запущена — ошибка; отчёт для копирования — итоги, версия, журнал' {
        if (-not [ClaudeNotifier.Ui.NotchHost]::Running) { (Get-NotifierDiagNotch).Level | Should -Be 'error' }
        $script:TrayDataRoot = Join-Path $TestDrive 'diag'
        New-Item -ItemType Directory $script:TrayDataRoot -Force | Out-Null
        Add-Content -LiteralPath (Join-Path $script:TrayDataRoot 'log.txt') -Value '2026-11-19T10:00:00.000Z [WARN] notch: что-то' -Encoding UTF8
        $items = @((New-NotifierDiagItem ok 'Хуки' 'Все'), (New-NotifierDiagItem warn 'Шторка' 'Сбоев: 1'))
        $r = Get-NotifierDiagReport -Items $items
        $r | Should -Match 'проверка работы'
        $r | Should -Match 'Версия: '
        $r | Should -Match 'notch: что-то'
        (Get-Command Show-NotifierDialog).Parameters.ContainsKey('Extra') | Should -Be $true
    }

    It 'выпуск: коммит из описания, архив и SHA-256 только с загрузок этого репозитория' {
        $sha = 'c' * 40
        $json = @{ tag_name = 'v1.2.0'; name = 'Claude Notifier v1.2.0'; body = "commit: $sha`n`nИзменения"
            assets = @(@{ browser_download_url = 'https://github.com/o/r/releases/download/v1.2.0/claude-notifier-v1.2.0.zip' },
                @{ browser_download_url = 'https://github.com/o/r/releases/download/v1.2.0/claude-notifier-v1.2.0.zip.sha256' }) } | ConvertTo-Json -Depth 4
        $rel = ConvertFrom-NotifierRelease -Json $json -Repo 'o/r'
        $rel.Tag | Should -Be 'v1.2.0'
        $rel.Sha | Should -Be $sha
        $rel.ZipUrl | Should -Match 'claude-notifier-v1\.2\.0\.zip$'
        $rel.HashUrl | Should -Match '\.zip\.sha256$'
        ConvertFrom-NotifierRelease -Json ($json -replace 'github.com/o/r', 'evil.com/o/r') -Repo 'o/r' | Should -Be $null
        ConvertFrom-NotifierRelease -Json ($json -replace 'commit: c+', 'нет коммита') -Repo 'o/r' | Should -Be $null
        $s = Get-NotifierUpdateScript -Repo 'o/r' -Sha $sha -DataRoot 'x' -ZipUrl $rel.ZipUrl -HashUrl $rel.HashUrl
        $s | Should -Match 'Get-FileHash'
        $s | Should -Match ([regex]::Escape($rel.ZipUrl))
        [void][scriptblock]::Create($s)
        { Get-NotifierUpdateScript -Repo 'o/r' -Sha $sha -DataRoot 'x' -ZipUrl 'https://evil.com/a.zip' -HashUrl $rel.HashUrl } | Should -Throw
    }

    It 'трей, канал «Выпуски»: выпуск новее — обновление из архива выпуска; выпусков нет — как ветка main' {
        $script:TrayDataRoot = Join-Path $TestDrive 'rel'
        New-Item -ItemType Directory $script:TrayDataRoot -Force | Out-Null
        $script:AppVersion = @{ Commit = 'a' * 40; Repo = 'o/r'; Installed = '' }
        $new = 'd' * 40
        $relJson = @{ tag_name = 'v2.0.0'; name = 'v2.0.0'; body = "commit: $new"
            assets = @(@{ browser_download_url = 'https://github.com/o/r/releases/download/v2.0.0/claude-notifier-v2.0.0.zip' },
                @{ browser_download_url = 'https://github.com/o/r/releases/download/v2.0.0/claude-notifier-v2.0.0.zip.sha256' }) } | ConvertTo-Json -Depth 4
        $script:relTask = [System.Threading.Tasks.Task]::FromResult($relJson)
        $script:cmpTask = [System.Threading.Tasks.Task]::FromResult("{`"status`":`"ahead`",`"ahead_by`":5,`"commits`":[{`"sha`":`"$new`",`"commit`":{`"message`":`"x`"}}]}")
        Mock Start-NotifierReleaseCheck { $script:relTask }
        Mock Start-NotifierUpdateCheck { $script:cmpTask }
        Mock Show-NotifierToast { $true }
        $script:TrayNoOutput = $true
        $script:UpdateTask = $null; $script:UpdateInfo = $null; $script:UpdateNotifiedSha = ''; $script:UpdateNextCheck = [datetime]::MinValue
        Invoke-NotifierUpdateTick   # запрос выпуска
        Invoke-NotifierUpdateTick   # выпуск получен → сравнение коммитов
        Invoke-NotifierUpdateTick   # результат
        Assert-MockCalled Start-NotifierUpdateCheck -Times 1 -Exactly -Scope It -ParameterFilter { $Branch -eq $new }
        $script:UpdateInfo.Sha | Should -Be $new
        $script:UpdateInfo.Tag | Should -Be 'v2.0.0'
        $script:UpdateInfo.ZipUrl | Should -Match 'v2\.0\.0\.zip$'
        # Выпусков нет (404) — сравнение с веткой main.
        Add-Type -AssemblyName System.Net.Http
        $tcs = New-Object 'System.Threading.Tasks.TaskCompletionSource[string]'
        $tcs.SetException((New-Object System.Net.Http.HttpRequestException 'Response status code does not indicate success: 404 (Not Found).'))
        $script:relTask = $tcs.Task
        $script:UpdateTask = $null; $script:UpdateInfo = $null; $script:UpdateNextCheck = [datetime]::MinValue
        Invoke-NotifierUpdateTick; Invoke-NotifierUpdateTick; Invoke-NotifierUpdateTick
        Assert-MockCalled Start-NotifierUpdateCheck -Times 1 -Exactly -Scope It -ParameterFilter { $Branch -eq 'main' }
        $script:UpdateInfo.ContainsKey('ZipUrl') | Should -Be $false
        $script:AppVersion = $null; $script:UpdateInfo = $null; $script:UpdateTask = $null
    }

    It 'выпадающий список: щелчок вне него закрывает (открыт — следит за мышью, внутри — не закрывает)' {
        $m = New-NotifierMenu -Theme ([ClaudeNotifier.Ui.Theme]::Create($true)) -Items @(@('Один', $null), @('Два', $null))
        try {
            $m.Show((New-Object System.Drawing.Point 200, 200))
            $m.Visible | Should -Be $true
            $inside = New-Object System.Drawing.Point ($m.Bounds.X + 5), ($m.Bounds.Y + 5)
            [ClaudeNotifier.Ui.Native]::InsideMenu($m, $inside) | Should -Be $true
            [ClaudeNotifier.Ui.Native]::InsideMenu($m, (New-Object System.Drawing.Point ($m.Bounds.Right + 50), ($m.Bounds.Bottom + 50))) | Should -Be $false
            $m.Close()
            [ClaudeNotifier.Ui.Native]::InsideMenu($m, $inside) | Should -Be $false   # закрытое — не мешает
        }
        finally { $m.Dispose() }
        (Get-Content -LiteralPath (Join-Path $repoRoot 'src\ClaudeNotifier.Ui.ps1') -Raw) | Should -Match 'CloseOnOutsideClick'
    }

    It 'картинка уведомления: маскот с эмоцией события, рисуется один раз и берётся из кэша' {
        $root = Join-Path $TestDrive 'logo'
        New-Item -ItemType Directory $root -Force | Out-Null
        $p1 = Get-NotifierToastLogo -Event ([pscustomobject]@{ type = 'error' }) -DataRoot $root
        Test-Path -LiteralPath $p1 | Should -Be $true
        $p1 | Should -Match '-error-v\d+\.png$'
        $img = [System.Drawing.Image]::FromFile($p1); try { $img.Width | Should -Be 96 } finally { $img.Dispose() }
        $t1 = (Get-Item $p1).LastWriteTimeUtc
        Start-Sleep -Milliseconds 30
        (Get-NotifierToastLogo -Event ([pscustomobject]@{ type = 'error' }) -DataRoot $root) | Should -Be $p1
        (Get-Item $p1).LastWriteTimeUtc | Should -Be $t1   # из кэша
        (Get-NotifierToastLogo -Event ([pscustomobject]@{ type = 'что-то' }) -DataRoot $root) | Should -Match '-done-v\d+\.png$'
    }

    It 'настройки: новые строки и значения по умолчанию' {
        $c = Get-NotifierDefaultConfig
        foreach ($k in @('mascot', 'mascots', 'sounds', 'seasonal', 'byProject', 'color')) { $c.notch.ContainsKey($k) | Should -Be $false -Because "notch.$k — прежние маскоты и игры" }
        $c.notch.digest | Should -Be $true
        $c.notch.digestHour | Should -Be 18
        $c.push.remind | Should -Be 30
        $c.update.channel | Should -Be 'release'
        $script:TrayDataRoot = Join-Path $TestDrive 'rows'
        New-Item -ItemType Directory $script:TrayDataRoot -Force | Out-Null
        # Старый config.json с настройками прежних маскотов читается молча: эти ключи просто не нужны.
        [IO.File]::WriteAllText((Join-Path $script:TrayDataRoot 'config.json'), '{"notch":{"digestHour":21,"sounds":"да","seasonal":false,"byProject":true,"color":"h60","mascot":"fox","mascots":{"mac":"bee"}},"update":{"channel":"main"},"push":{"remind":60}}')
        $c = Get-NotifierConfig -DataRoot $script:TrayDataRoot
        $c.notch.digestHour | Should -Be 21
        $c.notch.ContainsKey('mascot') | Should -Be $false
        $log = Join-Path $script:TrayDataRoot 'log.txt'
        if (Test-Path -LiteralPath $log) { (Get-Content -LiteralPath $log -Raw) | Should -Not -Match 'notch\.' }
        $c.update.channel | Should -Be 'main'
        $c.push.remind | Should -Be 60
        $keys = @(Get-NotifierNotchSettingsRows | ForEach-Object { $_.Key })
        foreach ($k in @('notch.digest', 'push.remind', 'update.channel')) { $keys -contains $k | Should -Be $false -Because $k }   # короткие настройки
        Get-NotifierSelectLabel 'notch.digest' | Should -Be 'В 21:00'
        Get-NotifierSelectLabel 'update.channel' | Should -Be 'Ветка main'
        Set-NotifierSelectValue -Key 'notch.digest' -Value 'off'
        (Get-NotifierConfig -DataRoot $script:TrayDataRoot).notch.digest | Should -Be $false
        Set-NotifierSelectValue -Key 'push.remind' -Value '120'
        (Get-NotifierConfig -DataRoot $script:TrayDataRoot).push.remind | Should -Be 120
    }
}
