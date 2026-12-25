# Windows test VM

A Hyper-V VM for checks that need a real Windows with several accounts: the [Windows sessions checklist](test-scenarios/windows-sessions.md) and the [service host checklist](test-scenarios/windows-service-host.md). Agents drive it with PowerShell Direct and keyboard input, without a console window.

Requirements: Windows Pro or Enterprise with Hyper-V, about 70 GB free, and membership in Hyper-V Administrators (once, in an elevated terminal, then sign out and in):

```
Add-LocalGroupMember -SID S-1-5-32-578 -Member "$env:USERDOMAIN\$env:USERNAME"
```

## Set up

VM files live in one folder outside the repository, `$vm` in the commands below. Set it in each shell, for example `$vm = 'D:\HyperV\gameover-win11'`. Keep the disk and checkpoints on an SSD (`Move-VMStorage` moves an existing VM): on a hard disk the guest is so slow that sign-ins time out.

1. Download the 64-bit English (United States) Windows 11 Enterprise ISO (not LTSC) from the [Evaluation Center](https://www.microsoft.com/en-us/evalcenter/download-windows-11-enterprise). Mount it and check that `Get-AuthenticodeSignature <drive>:\setup.exe` is `Valid` and signed by Microsoft.
2. Write an `autounattend.xml` that partitions the disk (EFI, MSR, Windows), installs image index 1, hides the OOBE pages and the online account screens, and creates the local accounts `parent` (Administrators), `child-a` and `child-b` (Users). Generate random passwords, keep them only in `$vm\accounts.txt`, and put the answer file on a second ISO (IMAPI2 needs no extra tool and no elevation). Delete that ISO after the installation.
3. Create and start the VM, then press a key for "Press any key to boot from CD or DVD":

```
New-VM -Name gameover-win11 -Generation 2 -MemoryStartupBytes 6GB -Path "$vm\vm" -NewVHDPath "$vm\disk.vhdx" -NewVHDSizeBytes 64GB
Set-VM -Name gameover-win11 -ProcessorCount 4 -StaticMemory -AutomaticCheckpointsEnabled $false
Set-VMKeyProtector -VMName gameover-win11 -NewLocalKeyProtector
Enable-VMTPM -VMName gameover-win11
$dvd = Add-VMDvdDrive -VMName gameover-win11 -Path <windows.iso> -Passthru
Add-VMDvdDrive -VMName gameover-win11 -Path <answer.iso>
Set-VMFirmware -VMName gameover-win11 -EnableSecureBoot On -FirstBootDevice $dvd
Start-VM gameover-win11
```

4. In the guest, turn off automatic updates, connect the adapter to `Default Switch`, activate the evaluation (`slmgr /ato`; without it the licence counts as expired and Windows shuts down regularly), and disconnect the adapter.
5. Check with `Invoke-Command -VMName gameover-win11` that only `parent` and the disabled built-in account are in `Administrators`. Remove the DVD drives, shut the guest down, and take the checkpoint: `Checkpoint-VM -Name gameover-win11 -SnapshotName clean`.

## Use

- Start every run from the checkpoint: `Restore-VMSnapshot -VMName gameover-win11 -Name clean`.
- Keyboard input goes through [`Msvm_Keyboard`](https://learn.microsoft.com/en-us/windows/win32/hyperv_v2/msvm-keyboard) (`TypeText`, `TypeKey`, `PressKey`, `ReleaseKey`, `TypeCtrlAltDel`); commands inside a user's session run as scheduled tasks with an interactive principal.
- Console cases need a basic session: `Set-VMHost -EnableEnhancedSessionMode $false`. Enhanced session mode uses Remote Desktop Services, so it is meant only for the remote desktop cases. The setting applies to every VM on the PC; restore the previous value afterwards.
- The evaluation lasts 90 days from activation; then set the VM up again.
- Delete the VM: `Stop-VM gameover-win11 -TurnOff`, `Remove-VM gameover-win11`, then delete the `$vm` folder.
