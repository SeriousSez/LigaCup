function Api($method, $path, $body, $token, $org, $expected = 200) {
    $headers = @{ Origin = $web }
    if ($token) { $headers.Authorization = "Bearer $token" }
    if ($org) { $headers['X-Organization-Id'] = "$org" }
    $options = @{ Method=$method; Uri=($base+$path); Headers=$headers; WebSession=$session
        MaximumRedirection=0; SkipHttpErrorCheck=$true; ErrorAction='Stop'; TimeoutSec=45 }
    if ($null -ne $body) { $options.Body = $body | ConvertTo-Json -Compress; $options.ContentType = 'application/json' }
    $reply = Invoke-WebRequest @options
    if ($reply.StatusCode -notin @($expected)) { throw "HTTP $($reply.StatusCode) during $method $path" }
    if ($reply.Content -and $reply.StatusCode -lt 300) { ConvertFrom-Json -InputObject $reply.Content }
}
function Require($condition,$text) { if (!$condition) { throw $text } }
function Set-LigaCupOwner {
    param($base, $web, $session, $adminName, $adminPassword, $username, $email, $password, [switch]$ApproveMissingMembership)
    $a = Api POST '/api/auth/login' @{username=$adminName;password=$adminPassword}
    $orgs = @(Api GET '/api/admin/platform/organizations/' $null $a.token | Where-Object { $_.slug -ceq 'ligacup-fodbold' -and $_.isActive })
    Require ($orgs.Count -eq 1) 'Target organization is ambiguous or inactive.'
    $id = $orgs[0].id
    $context = @(Api GET '/api/admin/organization/context' $null $a.token | Where-Object { $_.id -eq $id -and $_.role -eq 'Owner' })
    Require ($context.Count -eq 1) 'Operator needs active organization ownership.'
    $matches = @(Api GET '/api/admin/users/' $null $a.token | Where-Object { $_.username -eq $username -or $_.email -eq $email })
    $created = $false
    if (!$matches.Count) {
        $null = Api POST '/api/admin/users/' @{username=$username;email=$email;password=$password;role='Viewer'} $a.token
        $created = $true
    } else {
        Require ($matches.Count -eq 1 -and $matches[0].username -ceq $username -and $matches[0].email -ceq $email -and $matches[0].role -eq 'Viewer' -and $matches[0].isActive) 'Identity conflict. Review the existing account.'
    }
    $owner = Api POST '/api/auth/login' @{username=$username;password=$password}
    Require ($owner.username -ceq $username -and $owner.role -eq 'Viewer') 'Unexpected account privileges.'
    $members = @(Api GET '/api/admin/organization/members' $null $a.token $id | Where-Object username -eq $username)
    if (!$members.Count) {
        Require ($created -or $ApproveMissingMembership) 'Existing matching account lacks membership. Review before rerunning with -ApproveMissingMembership.'
        $null = Api PUT '/api/admin/organization/members' @{username=$username;role='Owner';isActive=$true;revision=$null} $a.token $id 204
    } else {
        Require ($members.Count -eq 1 -and $members[0].isActive -and $members[0].role -eq 'Owner') 'Existing membership differs. Explicit review required.'
    }
    $owned = @(Api GET '/api/admin/organization/context' $null $owner.token | Where-Object { $_.id -eq $id -and $_.role -eq 'Owner' })
    Require ($owned.Count -eq 1) 'Owner context verification failed.'
    $null = Api GET '/api/admin/tournaments/' $null $owner.token $id
    $verified = @(Api GET '/api/admin/organization/members' $null $owner.token $id | Where-Object { $_.username -ceq $username -and $_.role -eq 'Owner' -and $_.isActive })
    Require ($verified.Count -eq 1) 'Membership verification failed.'
    $null = Api PUT '/api/admin/organization/settings' @{name=$owned[0].name;description=$owned[0].description;contactEmail=$owned[0].contactEmail;revision='verification-stale'} $owner.token $id 409
    $null = Api GET '/api/admin/users/' $null $owner.token $id 403
    $null = Api GET '/api/admin/platform/organizations/' $null $owner.token $id 403
    return $created
}
