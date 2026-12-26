# Ф0: запрет spin-down физического диска и USB selective suspend.
# Не выполняет записей на E: и не меняет NTFS-сжатие существующих файлов.

$ErrorActionPreference = 'Stop'

# Отключение таймаута отключения диска при питании от сети
powercfg /change disk-timeout-ac 0
if ($LASTEXITCODE -ne 0) { throw "powercfg /change disk-timeout-ac завершился с кодом $LASTEXITCODE" }

# Отключение USB selective suspend (активная схема)
$usbGroup = '2a737441-1930-4402-8d77-b2bebba308a3'
$usbSetting = '48e6b7a6-50f5-4f70-a2ac-076b3afa7d0d'
powercfg /setacvalueindex SCHEME_CURRENT $usbGroup $usbSetting 0
powercfg /setactive SCHEME_CURRENT
if ($LASTEXITCODE -ne 0) { throw "Отключение USB selective suspend завершилось с кодом $LASTEXITCODE" }

Write-Host 'Энергопитание: disk-timeout-ac=0, USB selective suspend=OFF.'
Write-Host 'Проверь вручную в «Управление дисками», что планировка отключения диска для физического носителя не активна.'
Write-Host 'NTFS-сжатие на медиа-папках не использовать; новые тома создавать без флага сжатия.'
