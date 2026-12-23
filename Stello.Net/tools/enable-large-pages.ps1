<#
.SYNOPSIS
Gives a Windows account the "Lock pages in memory" right, which Stello needs for large memory pages.

.DESCRIPTION
Works on every Windows edition, also Home, which has no secpol.msc. Run it once in a terminal started with
"Run as administrator", then sign out and in again:

    powershell -ExecutionPolicy Bypass -File Stello.Net\tools\enable-large-pages.ps1

An administrator account must also start Stello or the benchmark with "Run as administrator".

.PARAMETER Account
The account, such as PC\name. Default: the account that runs the script.

.PARAMETER Remove
Takes the right away again.
#>
[CmdletBinding()]
param([string]$Account, [switch]$Remove)

$ErrorActionPreference = 'Stop'
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$administrator = [Security.Principal.WindowsBuiltInRole]::Administrator
if (-not ([Security.Principal.WindowsPrincipal]$identity).IsInRole($administrator)) {
    throw 'Start the terminal with "Run as administrator" first.'
}

$sid = if ($Account) {
    ([Security.Principal.NTAccount]$Account).Translate([Security.Principal.SecurityIdentifier])
} else {
    $identity.User
}

Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class StelloAccountRights
{
    [StructLayout(LayoutKind.Sequential)]
    private struct ObjectAttributes
    {
        public int Length;
        public IntPtr RootDirectory, ObjectName;
        public int Attributes;
        public IntPtr SecurityDescriptor, SecurityQualityOfService;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct UnicodeString
    {
        public ushort Length, MaximumLength;
        public IntPtr Buffer;
    }

    [DllImport("advapi32.dll")]
    private static extern uint LsaOpenPolicy(IntPtr system, ref ObjectAttributes attributes, uint access, out IntPtr policy);

    [DllImport("advapi32.dll")]
    private static extern uint LsaAddAccountRights(IntPtr policy, byte[] sid, UnicodeString[] rights, uint count);

    [DllImport("advapi32.dll")]
    private static extern uint LsaRemoveAccountRights(IntPtr policy, byte[] sid, byte all, UnicodeString[] rights, uint count);

    [DllImport("advapi32.dll")]
    private static extern uint LsaClose(IntPtr policy);

    [DllImport("advapi32.dll")]
    private static extern int LsaNtStatusToWinError(uint status);

    public static void Set(byte[] sid, string right, bool remove)
    {
        const uint CreateAccount = 0x10, LookupNames = 0x800;
        ObjectAttributes attributes = new ObjectAttributes();
        IntPtr policy;
        Check(LsaOpenPolicy(IntPtr.Zero, ref attributes, CreateAccount | LookupNames, out policy));
        UnicodeString name = new UnicodeString();
        name.Buffer = Marshal.StringToHGlobalUni(right);
        name.Length = (ushort)(2 * right.Length);
        name.MaximumLength = (ushort)(2 * right.Length + 2);
        try
        {
            UnicodeString[] rights = new UnicodeString[] { name };
            Check(remove
                ? LsaRemoveAccountRights(policy, sid, 0, rights, 1)
                : LsaAddAccountRights(policy, sid, rights, 1));
        }
        finally
        {
            Marshal.FreeHGlobal(name.Buffer);
            LsaClose(policy);
        }
    }

    private static void Check(uint status)
    {
        if (status != 0)
        {
            throw new Win32Exception(LsaNtStatusToWinError(status));
        }
    }
}
'@

$bytes = New-Object byte[] $sid.BinaryLength
$sid.GetBinaryForm($bytes, 0)
[StelloAccountRights]::Set($bytes, 'SeLockMemoryPrivilege', $Remove.IsPresent)

$name = $sid.Translate([Security.Principal.NTAccount]).Value
$done = if ($Remove) { 'no longer has' } else { 'now has' }
Write-Host "$name $done the ""Lock pages in memory"" right. Sign out and in again before you use it."
